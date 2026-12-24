using System.Text.Json;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using ShopHeist.Combat;
using ShopHeist.Localization;
using ShopHeist.State;
using ShopHeist.UI;
using STS2RitsuLib.Networking.ManagedActions;

namespace ShopHeist.Rob;

public enum RobVoteActionKind
{
	Propose = 0,
	Approve = 1,
	Reject = 2
}

/// <summary>直接抢劫联机投票载荷。</summary>
public sealed class RobVotePayload
{
	public int ActIndex { get; set; }
	public int Col { get; set; }
	public int Row { get; set; }
	public RobVoteActionKind Kind { get; set; }
}

/// <summary>
/// 直接抢劫联机投票网络动作：
/// - 单人模式：确认后立刻开战；
/// - 多人模式：发起者提议 → 所有队友弹出原生 NVerticalPopup 投票 → 全员同意则同步进入商人战，任一人拒绝则取消。
/// </summary>
internal static class RobVoteNetAction
{
	public static readonly RitsuLibManagedNetActionDescriptor<RobVotePayload> Descriptor = new(
		ModuleId: Entry.ModId,
		ActionKey: "rob_merchant_vote_v1",
		Serialize: static payload => JsonSerializer.SerializeToUtf8Bytes(payload),
		Deserialize: static bytes => JsonSerializer.Deserialize<RobVotePayload>(bytes)!,
		Execute: ExecuteAsync,
		ActionType: GameActionType.NonCombat);

	public static void Register()
	{
		RitsuLibManagedNetActions.Register(Descriptor);
		Log.Info($"[{Entry.ModId}] 抢劫投票网络动作已注册");
	}

	public static bool Request(RunManager runManager, RobVotePayload payload)
	{
		return RitsuLibManagedNetActions.Request(runManager, Descriptor, payload);
	}

	public static void ExecuteLocalFallback(Player localPlayer, RobVotePayload payload)
	{
		ExecuteCore(localPlayer, payload);
	}

	private static Task ExecuteAsync(RitsuLibManagedNetActionContext<RobVotePayload> context)
	{
		ExecuteCore(context.Player, context.Message);
		return Task.CompletedTask;
	}

	private static void ExecuteCore(Player sender, RobVotePayload payload)
	{
		RunManager? runManager = RunManager.Instance;
		RunState? state = runManager?.DebugOnlyGetState();
		if (runManager == null || state == null)
		{
			return;
		}

		MapCoord? coord = state.CurrentMapCoord;
		if (coord is not MapCoord current ||
		    state.CurrentActIndex != payload.ActIndex ||
		    current.col != payload.Col ||
		    current.row != payload.Row ||
		    state.CurrentRoom is not MerchantRoom shop)
		{
			return;
		}

		CurrentShopTracker tracker = ShopSessionState.GetOrCreateShopTracker(state);
		if (tracker.CombatTriggered || ShopHeistRunData.IsCurrentActRobbed(state))
		{
			return;
		}

		int totalPlayers = state.Players.Count;
		string senderName = sender.Character.Title.GetFormattedText();

		switch (payload.Kind)
		{
			case RobVoteActionKind.Reject:
			{
				if (tracker.RobVote == null)
				{
					return;
				}

				tracker.RobVote = null;
				NativePopupHelper.CloseActiveModPopup();
				NativeBubbleHelper.ShowMerchantBubble(ShopHeistText.RobVoteRejectedBubble(senderName));
				Log.Info($"[{Entry.ModId}] 玩家 {senderName} 拒绝了直接抢劫");
				return;
			}

			case RobVoteActionKind.Propose:
			{
				tracker.RobVote ??= new ActiveRobVote { ProposerNetId = sender.NetId };
				tracker.RobVote.ApprovedNetIds.Add(sender.NetId);

				if (tracker.RobVote.ApprovedNetIds.Count >= totalPlayers)
				{
					StartRobberyNow(runManager, state, shop, tracker);
					return;
				}

				if (LocalContext.IsMe(sender))
				{
					NativeBubbleHelper.ShowMerchantBubble(
						ShopHeistText.RobVoteWaitingBubble(tracker.RobVote.ApprovedNetIds.Count, totalPlayers));
				}
				else
				{
					// 向未投票队友弹出与游戏本体完全一致的原生确认窗
					Player? localPlayer = LocalContext.GetMe(state);
					if (localPlayer != null && !tracker.RobVote.ApprovedNetIds.Contains(localPlayer.NetId))
					{
						RobMerchantController.ShowTeammateVotePopup(senderName, payload, tracker.RobVote.ApprovedNetIds.Count, totalPlayers);
					}
				}
				return;
			}

			case RobVoteActionKind.Approve:
			{
				if (tracker.RobVote == null)
				{
					return;
				}

				tracker.RobVote.ApprovedNetIds.Add(sender.NetId);
				if (tracker.RobVote.ApprovedNetIds.Count >= totalPlayers)
				{
					StartRobberyNow(runManager, state, shop, tracker);
				}
				else
				{
					NativeBubbleHelper.ShowMerchantBubble(
						ShopHeistText.RobVoteWaitingBubble(tracker.RobVote.ApprovedNetIds.Count, totalPlayers));
				}
				return;
			}
		}
	}

	private static void StartRobberyNow(RunManager runManager, RunState state, MerchantRoom shop, CurrentShopTracker tracker)
	{
		tracker.CombatTriggered = true;
		tracker.RobVote = null;
		NativePopupHelper.CloseActiveModPopup();
		NativeFeedbackHelper.PlayMerchantEnraged();
		NativeBubbleHelper.ShowMerchantBubble(ShopHeistText.RobStartCombatBubble());

		Log.Info($"[{Entry.ModId}] 全员同意直接抢劫，进入商人战斗");
		ShopCombatLauncher.LaunchDirectRobbery(runManager, state, shop);
	}
}

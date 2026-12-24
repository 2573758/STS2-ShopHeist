using System.Text.Json;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using ShopHeist.Combat;
using ShopHeist.Config;
using ShopHeist.Localization;
using ShopHeist.State;
using ShopHeist.UI;
using STS2RitsuLib.Networking.ManagedActions;

namespace ShopHeist.Steal;

/// <summary>偷窃动作载荷（广播给所有端确定性掷骰子并结算）。</summary>
public sealed class StealAttemptPayload
{
	public int ActIndex { get; set; }
	public int Col { get; set; }
	public int Row { get; set; }

	public StealItemKind ItemKind { get; set; }

	/// <summary>商品所属池索引（卡牌分角色卡/无色卡，配合 SlotIndex 精确定位本地槽位）。</summary>
	public bool IsColorlessCard { get; set; }
	public int SlotIndex { get; set; }

	/// <summary>ModelId.ToString()，格式为 "Category.Entry"，用于跨端重建战斗奖励。</summary>
	public string ModelId { get; set; } = string.Empty;
	public int UpgradeLevel { get; set; }
	public string ItemDisplayName { get; set; } = string.Empty;

	public int OriginalCost { get; set; }
	public int SuccessChancePercent { get; set; }
}

/// <summary>
/// 偷窃联机托管网络动作：
/// - 全端按确定性骰子（1~100）判定成败，绝不产生联机分歧；
/// - 成功：窃贼端无偿拿走商品（禁快递员补货），本店连偷次数 +1；
/// - 第 1 次失手（且金币足够交罚款）：扣除罚款并存入本店罚款池，原版气泡警告全队；
/// - 累计达到失手阈值（默认 2 次）或交不起罚款：立刻触发全队商人战斗，把罚款池和目标商品放入战斗奖励！
/// </summary>
internal static class StealNetAction
{
	public static readonly RitsuLibManagedNetActionDescriptor<StealAttemptPayload> Descriptor = new(
		ModuleId: Entry.ModId,
		ActionKey: "steal_shop_item_v1",
		Serialize: static payload => JsonSerializer.SerializeToUtf8Bytes(payload),
		Deserialize: static bytes => JsonSerializer.Deserialize<StealAttemptPayload>(bytes)!,
		Execute: ExecuteAsync,
		ActionType: GameActionType.NonCombat);

	public static void Register()
	{
		RitsuLibManagedNetActions.Register(Descriptor);
		Log.Info($"[{Entry.ModId}] 偷窃网络动作已注册");
	}

	public static bool Request(RunManager runManager, StealAttemptPayload payload)
	{
		return RitsuLibManagedNetActions.Request(runManager, Descriptor, payload);
	}

	public static async Task ExecuteLocalFallbackAsync(Player localPlayer, StealAttemptPayload payload)
	{
		await ExecuteCoreAsync(localPlayer, payload);
	}

	private static Task ExecuteAsync(RitsuLibManagedNetActionContext<StealAttemptPayload> context)
	{
		return ExecuteCoreAsync(context.Player, context.Message);
	}

	private static async Task ExecuteCoreAsync(Player thief, StealAttemptPayload payload)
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
		    state.CurrentRoom is not MerchantRoom)
		{
			Log.Warn($"[{Entry.ModId}] 忽略过期偷窃动作（坐标或房间已变化）");
			return;
		}

		CurrentShopTracker tracker = ShopSessionState.GetOrCreateShopTracker(state);
		if (tracker.CombatTriggered || ShopHeistRunData.IsFreeShopHere(state))
		{
			return;
		}

		tracker.StealAttemptSequence++;
		int chance = Math.Clamp(payload.SuccessChancePercent, 1, 99);
		int roll = StealOddsCalculator.RollDeterministicD100(
			state,
			payload.ActIndex,
			payload.Col,
			payload.Row,
			tracker.StealAttemptSequence,
			thief.NetId,
			payload.ModelId);

		bool success = roll <= chance;
		string thiefName = thief.Character.Title.GetFormattedText();

		Log.Info($"[{Entry.ModId}] 偷窃判定：玩家={thiefName}({thief.NetId}) 物品={payload.ItemDisplayName} 骰子={roll}/{chance} 成功={success}");

		if (success)
		{
			tracker.SuccessfulSteals++;
			await HandleStealSuccessAsync(thief, payload, roll, chance);
			return;
		}

		await HandleStealFailureAsync(runManager, state, tracker, thief, thiefName, payload, roll, chance);
	}

	private static async Task HandleStealSuccessAsync(Player thief, StealAttemptPayload payload, int roll, int chance)
	{
		if (LocalContext.IsMe(thief))
		{
			MerchantEntry? entry = StealService.ResolveLocalEntry(payload);
			MerchantInventory? inventory = StealService.GetLocalInventory();
			if (entry != null && entry.IsStocked && inventory != null)
			{
				ShopSessionState.SuppressRefillForSteal = true;
				try
				{
					await entry.OnTryPurchaseWrapper(inventory, ignoreCost: true);
				}
				finally
				{
					ShopSessionState.SuppressRefillForSteal = false;
				}
			}

			NativeBubbleHelper.ShowMerchantBubble(
				ShopHeistText.StealSuccessSelfBubble(payload.ItemDisplayName, roll, chance));
		}
		else
		{
			string thiefName = thief.Character.Title.GetFormattedText();
			NativeBubbleHelper.ShowMerchantBubble(
				ShopHeistText.StealSuccessTeammateBubble(thiefName));
		}
	}

	private static async Task HandleStealFailureAsync(
		RunManager runManager,
		RunState state,
		CurrentShopTracker tracker,
		Player thief,
		string thiefName,
		StealAttemptPayload payload,
		int roll,
		int chance)
	{
		ShopHeistConfig cfg = ShopHeistSettings.Current;
		int threshold = Math.Max(1, cfg.StealFailuresBeforeCombat);
		int fine = StealOddsCalculator.CalculateFineGold(payload.OriginalCost);

		tracker.FailedSteals++;

		bool reachedCombatThreshold = tracker.FailedSteals >= threshold;
		bool canAffordFine = thief.Gold >= fine;

		// 未达战斗阈值 且 金币足够交罚款 → 扣除罚款并记入本店罚款池，警告全队
		if (!reachedCombatThreshold && canAffordFine)
		{
			await PlayerCmd.LoseGold(fine, thief, GoldLossType.Lost);
			tracker.AddFine(thief.NetId, fine);

			NativeBubbleHelper.ShowMerchantBubble(
				ShopHeistText.StealFailFinedBubble(thiefName, fine, tracker.FailedSteals, threshold, roll, chance));
			return;
		}

		// 达到失手阈值（默认第 2 次）或 交不起罚款 → 商人彻底翻脸，全队进入战斗！
		tracker.CombatTriggered = true;
		tracker.RobVote = null;

		string angryLine = !canAffordFine && !reachedCombatThreshold
			? ShopHeistText.StealFailBrokeCombatBubble(thiefName, fine)
			: ShopHeistText.StealFailEscalatedCombatBubble(thiefName, tracker.FailedSteals, threshold);

		NativeBubbleHelper.ShowMerchantBubble(angryLine);
		NativePopupHelper.CloseActiveModPopup();

		ShopCombatLauncher.LaunchStealCaughtCombat(runManager, state, tracker, thief, payload);
	}
}

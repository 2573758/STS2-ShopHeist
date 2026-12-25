using System.Text.Json;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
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
/// 1. 同步确定性计算骰子结果并立刻提交状态变更（不阻塞动作队列，且任何端都零分歧）；
/// 2. 播放原生风格 D100 尖塔黄铜骰子动画（本地全屏居中 / 队友顶部紧凑播报 / 触发战斗全员高亮演出）；
/// 3. 落地瞬间精准同步原版音效、屏幕震动、槽位抖动与罚款/拿货/进战流程。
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

	public static Task ExecuteLocalFallbackAsync(Player localPlayer, StealAttemptPayload payload)
	{
		ExecuteCore(localPlayer, payload);
		return Task.CompletedTask;
	}

	private static Task ExecuteAsync(RitsuLibManagedNetActionContext<StealAttemptPayload> context)
	{
		ExecuteCore(context.Player, context.Message);
		return Task.CompletedTask;
	}

	private static void ExecuteCore(Player thief, StealAttemptPayload payload)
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

		// ---- 阶段 1：全端同步确定性判定与状态入账（不 await 动画，确保网络队列永不阻塞/分歧） ----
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
		bool isLocalThief = LocalContext.IsMe(thief);
		string thiefName = thief.Character.Title.GetFormattedText();

		Log.Info($"[{Entry.ModId}] 偷窃判定：玩家={thiefName}({thief.NetId}) 物品={payload.ItemDisplayName} 骰子={roll}/{chance} 成功={success}");

		if (success)
		{
			tracker.SuccessfulSteals++;
			var visual = new StealDiceVisualRequest(
				ActorName: thiefName,
				ItemName: payload.ItemDisplayName,
				FinalRoll: roll,
				TargetChance: chance,
				Verdict: DiceVerdictKind.Success,
				VerdictHeadline: ShopHeistText.DiceSuccessHeadline(),
				VerdictSubline: ShopHeistText.DiceSuccessSubline(roll, chance, payload.ItemDisplayName),
				CompactCoopMode: !isLocalThief);

			TaskHelper.RunSafely(PlayStealSuccessSequenceAsync(runManager, tracker, thief, thiefName, isLocalThief, payload, roll, chance, visual));
			return;
		}

		ShopHeistConfig cfg = ShopHeistSettings.Current;
		int threshold = Math.Max(1, cfg.StealFailuresBeforeCombat);
		int fine = StealOddsCalculator.CalculateFineGold(payload.OriginalCost);

		tracker.FailedSteals++;
		int failedNow = tracker.FailedSteals;
		bool reachedCombatThreshold = failedNow >= threshold;
		bool canAffordFine = thief.Gold >= fine;

		if (!reachedCombatThreshold && canAffordFine)
		{
			// 罚款同步记入没收金库；实际扣钱与音效紧贴骰子落地瞬间执行
			tracker.AddFine(thief.NetId, fine);
			var visual = new StealDiceVisualRequest(
				ActorName: thiefName,
				ItemName: payload.ItemDisplayName,
				FinalRoll: roll,
				TargetChance: chance,
				Verdict: DiceVerdictKind.Fined,
				VerdictHeadline: ShopHeistText.DiceFinedHeadline(fine),
				VerdictSubline: ShopHeistText.DiceFinedSubline(roll, chance, failedNow, threshold),
				CompactCoopMode: !isLocalThief);

			TaskHelper.RunSafely(PlayStealFinedSequenceAsync(tracker, thief, thiefName, isLocalThief, fine, failedNow, threshold, roll, chance, visual));
			return;
		}

		// 达到失手阈值（默认第 2 次）或交不起罚款 → 立刻锁定战斗标志并关闭一切旧弹窗，
		// 播放完戏剧性骰子演出与商人狂笑后再切入战斗房，让全队都能看清翻车瞬间！
		tracker.CombatTriggered = true;
		tracker.RobVote = null;
		NativePopupHelper.CloseActiveModPopup();

		bool brokeTrigger = !canAffordFine && !reachedCombatThreshold;
		var combatVisual = new StealDiceVisualRequest(
			ActorName: thiefName,
			ItemName: payload.ItemDisplayName,
			FinalRoll: roll,
			TargetChance: chance,
			Verdict: DiceVerdictKind.CombatTriggered,
			VerdictHeadline: brokeTrigger
				? ShopHeistText.DiceCombatBrokeHeadline()
				: ShopHeistText.DiceCombatEscalatedHeadline(),
			VerdictSubline: brokeTrigger
				? ShopHeistText.DiceCombatBrokeSubline(roll, chance, fine)
				: ShopHeistText.DiceCombatEscalatedSubline(roll, chance, failedNow, threshold, payload.ItemDisplayName),
			CompactCoopMode: false); // 全队进战：所有人居中观看高燃翻车结算！

		TaskHelper.RunSafely(PlayStealCombatSequenceAsync(
			runManager, state, tracker, thief, thiefName, payload, fine, failedNow, threshold, brokeTrigger, combatVisual));
	}

	private static async Task PlayStealSuccessSequenceAsync(
		RunManager runManager,
		CurrentShopTracker tracker,
		Player thief,
		string thiefName,
		bool isLocalThief,
		StealAttemptPayload payload,
		int roll,
		int chance,
		StealDiceVisualRequest visual)
	{
		// 先锁定目标槽位与库存引用；联机队友端立刻同步入库避免退出商店时状态滞后，本地窃贼端则在骰子落地瞬间拿走商品
		MerchantInventory? inventory = StealService.GetInventoryForPlayer(runManager, thief);
		MerchantEntry? entry = StealService.ResolveEntry(inventory, payload);

		if (isLocalThief)
		{
			tracker.StealAnimationInProgress = true;
		}

		try
		{
			if (!isLocalThief)
			{
				await GrantStolenEntryAsync(inventory, entry);
			}

			await NStealDiceOverlay.PlayAsync(visual);

			if (isLocalThief)
			{
				await GrantStolenEntryAsync(inventory, entry);
				NativeFeedbackHelper.PlayStealSuccess();
				NativeBubbleHelper.ShowMerchantBubble(
					ShopHeistText.StealSuccessSelfBubble(payload.ItemDisplayName, roll, chance));
			}
			else
			{
				NativeBubbleHelper.ShowMerchantBubble(
					ShopHeistText.StealSuccessTeammateBubble(thiefName));
			}
		}
		finally
		{
			if (isLocalThief)
			{
				tracker.StealAnimationInProgress = false;
			}
		}
	}

	private static async Task GrantStolenEntryAsync(MerchantInventory? inventory, MerchantEntry? entry)
	{
		if (entry == null || !entry.IsStocked || inventory == null)
		{
			return;
		}

		ShopSessionState.SuppressRefillForSteal = true;
		try
		{
			await entry.OnTryPurchaseUnsynchronized(inventory, ignoreCost: true);
		}
		finally
		{
			ShopSessionState.SuppressRefillForSteal = false;
		}
	}

	private static async Task PlayStealFinedSequenceAsync(
		CurrentShopTracker tracker,
		Player thief,
		string thiefName,
		bool isLocalThief,
		int fine,
		int failedNow,
		int threshold,
		int roll,
		int chance,
		StealDiceVisualRequest visual)
	{
		if (isLocalThief)
		{
			tracker.StealAnimationInProgress = true;
		}

		bool goldDeducted = false;
		try
		{
			await NStealDiceOverlay.PlayAsync(visual);
			await PlayerCmd.LoseGold(fine, thief, GoldLossType.Lost);
			goldDeducted = true;

			if (isLocalThief)
			{
				NativeFeedbackHelper.ShakeSlotOnFail(StealService.GetLastTargetedSlot());
			}

			NativeBubbleHelper.ShowMerchantBubble(
				ShopHeistText.StealFailFinedBubble(thiefName, fine, failedNow, threshold, roll, chance));
		}
		finally
		{
			// 兜底保证即使中途发生意外关闭，罚款也绝不会漏扣导致联机不同步
			if (!goldDeducted)
			{
				await PlayerCmd.LoseGold(fine, thief, GoldLossType.Lost);
			}

			if (isLocalThief)
			{
				tracker.StealAnimationInProgress = false;
			}
		}
	}

	private static async Task PlayStealCombatSequenceAsync(
		RunManager runManager,
		RunState state,
		CurrentShopTracker tracker,
		Player thief,
		string thiefName,
		StealAttemptPayload payload,
		int fine,
		int failedNow,
		int threshold,
		bool brokeTrigger,
		StealDiceVisualRequest visual)
	{
		tracker.StealAnimationInProgress = true;
		try
		{
			await NStealDiceOverlay.PlayAsync(visual);

			string angryLine = brokeTrigger
				? ShopHeistText.StealFailBrokeCombatBubble(thiefName, fine)
				: ShopHeistText.StealFailEscalatedCombatBubble(thiefName, failedNow, threshold);

			NativeBubbleHelper.ShowMerchantBubble(angryLine);
			await Task.Delay(350);
		}
		finally
		{
			tracker.StealAnimationInProgress = false;
			ShopCombatLauncher.LaunchStealCaughtCombat(runManager, state, tracker, thief, payload);
		}
	}
}

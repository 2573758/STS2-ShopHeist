using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using ShopHeist.Config;
using ShopHeist.Localization;
using ShopHeist.State;
using ShopHeist.UI;

namespace ShopHeist.Steal;

/// <summary>
/// 本地偷窃交互服务：定位商品槽位、弹出原生确认窗、并将偷窃动作提交到联机队列。
/// </summary>
internal static class StealService
{
	private static WeakReference<NMerchantSlot>? _lastTargetedSlot;

	public static NMerchantSlot? GetLastTargetedSlot()
	{
		if (_lastTargetedSlot != null && _lastTargetedSlot.TryGetTarget(out NMerchantSlot? slot))
		{
			return slot;
		}
		return null;
	}

	public static bool CanStealEntry(MerchantEntry? entry, RunState? state)
	{
		if (!ShopHeistSettings.Current.EnableStealing)
		{
			return false;
		}

		if (entry == null || !entry.IsStocked || state == null)
		{
			return false;
		}

		if (entry is not (MerchantCardEntry or MerchantRelicEntry or MerchantPotionEntry))
		{
			return false;
		}

		if (state.CurrentRoom is not MerchantRoom)
		{
			return false;
		}

		// 免费商店（已直接抢赢）不再需要偷窃
		if (ShopHeistRunData.IsFreeShopHere(state))
		{
			return false;
		}

		CurrentShopTracker tracker = ShopSessionState.GetOrCreateShopTracker(state);
		return !tracker.CombatTriggered && !tracker.StealAnimationInProgress;
	}

	/// <summary>右键商品槽位后打开原生样式确认窗，显示成功率、失手次数与罚款规则。</summary>
	public static void PromptStealForSlot(NMerchantSlot slot)
	{
		RunState? state = RunManager.Instance?.DebugOnlyGetState();
		if (state == null || !CanStealEntry(slot.Entry, state))
		{
			return;
		}

		if (state.CurrentMapCoord is not MapCoord coord)
		{
			return;
		}

		MerchantInventory? inventory = GetLocalInventory();
		if (inventory == null)
		{
			return;
		}

		StealAttemptPayload? payload = BuildPayload(slot.Entry, inventory, state, coord);
		if (payload == null)
		{
			return;
		}

		_lastTargetedSlot = new WeakReference<NMerchantSlot>(slot);
		NativeFeedbackHelper.PointMerchantHandAt(slot);

		CurrentShopTracker tracker = ShopSessionState.GetOrCreateShopTracker(state);
		int fine = StealOddsCalculator.CalculateFineGold(payload.OriginalCost);
		int threshold = Math.Max(1, ShopHeistSettings.Current.StealFailuresBeforeCombat);
		Player? me = LocalContext.GetMe(state);
		bool willTriggerCombatOnFail = (tracker.FailedSteals + 1) >= threshold || (me != null && me.Gold < fine);

		string title = ShopHeistText.StealConfirmTitle(payload.ItemDisplayName);
		string body = ShopHeistText.StealConfirmBody(
			payload.ItemDisplayName,
			payload.SuccessChancePercent,
			fine,
			tracker.FailedSteals,
			threshold,
			willTriggerCombatOnFail,
			tracker.GetTotalFinedGold());

		NativePopupHelper.ShowConfirm(
			title,
			body,
			onConfirm: () => SubmitStealRequest(payload),
			onCancel: static () => Log.Info($"[{Entry.ModId}] 玩家取消了本次偷窃"));
	}

	private static void SubmitStealRequest(StealAttemptPayload payload)
	{
		RunManager? runManager = RunManager.Instance;
		RunState? state = runManager?.DebugOnlyGetState();
		if (runManager == null || state == null)
		{
			return;
		}

		bool queued = false;
		try
		{
			queued = StealNetAction.Request(runManager, payload);
		}
		catch (Exception e)
		{
			Log.Error($"[{Entry.ModId}] 偷窃网络动作入队异常: {e}");
		}

		if (!queued)
		{
			Player? me = LocalContext.GetMe(state);
			if (me != null)
			{
				Log.Warn($"[{Entry.ModId}] 偷窃网络动作入队失败，回退到本地执行");
				TaskHelper.RunSafely(StealNetAction.ExecuteLocalFallbackAsync(me, payload));
			}
		}
	}

	public static MerchantInventory? GetLocalInventory()
	{
		return NMerchantRoom.Instance?.Inventory?.Inventory;
	}

	public static MerchantInventory? GetInventoryForPlayer(RunManager runManager, Player player)
	{
		try
		{
			return runManager.MerchantSynchronizer.GetInventoryFor(player);
		}
		catch
		{
			return LocalContext.IsMe(player) ? GetLocalInventory() : null;
		}
	}

	public static MerchantEntry? ResolveEntry(MerchantInventory? inventory, StealAttemptPayload payload)
	{
		if (inventory == null || payload.SlotIndex < 0)
		{
			return null;
		}

		return payload.ItemKind switch
		{
			StealItemKind.Card when payload.IsColorlessCard && payload.SlotIndex < inventory.ColorlessCardEntries.Count
				=> inventory.ColorlessCardEntries[payload.SlotIndex],
			StealItemKind.Card when !payload.IsColorlessCard && payload.SlotIndex < inventory.CharacterCardEntries.Count
				=> inventory.CharacterCardEntries[payload.SlotIndex],
			StealItemKind.Relic when payload.SlotIndex < inventory.RelicEntries.Count
				=> inventory.RelicEntries[payload.SlotIndex],
			StealItemKind.Potion when payload.SlotIndex < inventory.PotionEntries.Count
				=> inventory.PotionEntries[payload.SlotIndex],
			_ => null
		};
	}

	public static MerchantEntry? ResolveLocalEntry(StealAttemptPayload payload)
	{
		return ResolveEntry(GetLocalInventory(), payload);
	}

	private static StealAttemptPayload? BuildPayload(
		MerchantEntry entry,
		MerchantInventory inventory,
		RunState state,
		MapCoord coord)
	{
		CurrentShopTracker tracker = ShopSessionState.GetOrCreateShopTracker(state);
		int chance = StealOddsCalculator.CalculateSuccessChance(entry, tracker);

		switch (entry)
		{
			case MerchantCardEntry cardEntry when cardEntry.CreationResult?.Card is { } card:
			{
				int idx = IndexOf(inventory.CharacterCardEntries, cardEntry);
				bool isColorless = false;
				if (idx < 0)
				{
					idx = IndexOf(inventory.ColorlessCardEntries, cardEntry);
					isColorless = true;
				}

				if (idx < 0)
				{
					return null;
				}

				return new StealAttemptPayload
				{
					ActIndex = state.CurrentActIndex,
					Col = coord.col,
					Row = coord.row,
					ItemKind = StealItemKind.Card,
					IsColorlessCard = isColorless,
					SlotIndex = idx,
					ModelId = card.Id.ToString(),
					UpgradeLevel = card.CurrentUpgradeLevel,
					ItemDisplayName = card.TitleLocString.GetFormattedText(),
					OriginalCost = Math.Max(1, cardEntry.Cost),
					SuccessChancePercent = chance
				};
			}
			case MerchantRelicEntry relicEntry when relicEntry.Model is { } relic:
			{
				int idx = IndexOf(inventory.RelicEntries, relicEntry);
				if (idx < 0)
				{
					return null;
				}

				return new StealAttemptPayload
				{
					ActIndex = state.CurrentActIndex,
					Col = coord.col,
					Row = coord.row,
					ItemKind = StealItemKind.Relic,
					SlotIndex = idx,
					ModelId = relic.Id.ToString(),
					ItemDisplayName = relic.Title.GetFormattedText(),
					OriginalCost = Math.Max(1, relicEntry.Cost),
					SuccessChancePercent = chance
				};
			}
			case MerchantPotionEntry potionEntry when potionEntry.Model is { } potion:
			{
				int idx = IndexOf(inventory.PotionEntries, potionEntry);
				if (idx < 0)
				{
					return null;
				}

				return new StealAttemptPayload
				{
					ActIndex = state.CurrentActIndex,
					Col = coord.col,
					Row = coord.row,
					ItemKind = StealItemKind.Potion,
					SlotIndex = idx,
					ModelId = potion.Id.ToString(),
					ItemDisplayName = potion.Title.GetFormattedText(),
					OriginalCost = Math.Max(1, potionEntry.Cost),
					SuccessChancePercent = chance
				};
			}
			default:
				return null;
		}
	}

	private static int IndexOf<T>(IReadOnlyList<T> list, T item) where T : class
	{
		for (int i = 0; i < list.Count; i++)
		{
			if (ReferenceEquals(list[i], item))
			{
				return i;
			}
		}

		return -1;
	}
}

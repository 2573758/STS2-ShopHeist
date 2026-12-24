using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Runs;
using ShopHeist.Config;
using ShopHeist.Localization;
using ShopHeist.State;
using ShopHeist.Steal;
using ShopHeist.UI;

namespace ShopHeist.Patches;

/// <summary>
/// 商店商品槽位偷窃补丁：
/// 1. 统一在基类 <see cref="NMerchantSlot"/> 的 <c>OnMouseReleased</c> 拦截右键释放，
///    同时覆盖卡牌（<see cref="NMerchantCard"/>）、遗物（<see cref="NMerchantRelic"/>）与药水（<see cref="NMerchantPotion"/>）；
///    按住 Shift + 右键保留原版商品预览；
/// 2. 在商品原版 <see cref="NHoverTipSet"/> 悬浮提示卡片末尾无缝追加一条原版风格的偷窃概率提示。
/// </summary>
[HarmonyPatch]
internal static class MerchantSlotStealPatch
{
	[HarmonyPatch(typeof(NMerchantSlot), "OnMouseReleased")]
	[HarmonyPrefix]
	private static bool SlotOnMouseReleased_Prefix(
		NMerchantSlot __instance,
		InputEvent inputEvent,
		bool ____isHovered,
		bool ____ignoreMouseRelease)
	{
		if (!____isHovered || ____ignoreMouseRelease)
		{
			return true;
		}

		if (inputEvent is not InputEventMouseButton { ButtonIndex: MouseButton.Right })
		{
			return true;
		}

		// 按住 Shift + 右键保留游戏原版右键预览功能
		if (Input.IsKeyPressed(Key.Shift))
		{
			return true;
		}

		RunState? state = RunManager.Instance?.DebugOnlyGetState();
		if (!StealService.CanStealEntry(__instance.Entry, state))
		{
			return true;
		}

		StealService.PromptStealForSlot(__instance);
		return false;
	}

	/// <summary>
	/// 在商品原生 HoverTip 集合里追加一张原版样式的偷窃概率提示卡。
	/// </summary>
	[HarmonyPatch(
		typeof(NHoverTipSet),
		nameof(NHoverTipSet.CreateAndShow),
		new[] { typeof(Control), typeof(IEnumerable<IHoverTip>), typeof(HoverTipAlignment) })]
	[HarmonyPrefix]
	private static void AppendStealHoverTip_Prefix(Control owner, ref IEnumerable<IHoverTip> hoverTips)
	{
		if (owner is not NMerchantSlot slot)
		{
			return;
		}

		RunState? state = RunManager.Instance?.DebugOnlyGetState();
		if (state == null || !StealService.CanStealEntry(slot.Entry, state))
		{
			return;
		}

		CurrentShopTracker tracker = ShopSessionState.GetOrCreateShopTracker(state);
		int chance = StealOddsCalculator.CalculateSuccessChance(slot.Entry, tracker);
		int fine = StealOddsCalculator.CalculateFineGold(Math.Max(1, slot.Entry.Cost));
		int threshold = Math.Max(1, ShopHeistSettings.Current.StealFailuresBeforeCombat);

		IHoverTip? tip = NativeHoverTipHelper.CreateNativeTip(
			id: $"{Entry.ModId}.steal_tip",
			title: ShopHeistText.StealHoverTipTitle(),
			description: ShopHeistText.StealHoverTipBody(chance, fine, tracker.FailedSteals, threshold));

		if (tip == null)
		{
			return;
		}

		var combined = new List<IHoverTip>(hoverTips) { tip };
		hoverTips = combined;
	}
}

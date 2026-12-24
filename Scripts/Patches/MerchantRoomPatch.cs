using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using ShopHeist.Localization;
using ShopHeist.Rob;
using ShopHeist.State;
using ShopHeist.UI;

namespace ShopHeist.Patches;

/// <summary>
/// 商店房间入口补丁：
/// 1. 若当前层（Act）已经被直接抢劫过，且当前节点不是刚抢赢的那家免费商店 → 隐藏商人按钮并冒出原生提示气泡；
/// 2. 否则挂载对原版 <see cref="NMerchantButton"/> 的监听：支持频繁右键戳商人，或反复点击商人触发“直接抢劫”原版确认窗；
/// 3. 不在画面上添加任何非原生按钮，保持 100% 游戏本体视觉。
/// </summary>
[HarmonyPatch(typeof(NStandardMerchantRoom), nameof(NStandardMerchantRoom._Ready))]
internal static class MerchantRoomPatch
{
	private const string PokeListenerMeta = "ShopHeistPokeHooked";

	private static void Postfix(NStandardMerchantRoom __instance)
	{
		RunState? state = RunManager.Instance?.DebugOnlyGetState();
		if (state == null || state.CurrentRoom is not MerchantRoom)
		{
			return;
		}

		ShopSessionState.EnsureRun(state);
		ShopSessionState.SuppressHistoryAppend = false;
		ShopSessionState.GetOrCreateShopTracker(state);
		RobMerchantController.ResetForShop(state);

		bool isFreeShop = ShopHeistRunData.IsFreeShopHere(state);
		bool actAlreadyRobbed = ShopHeistRunData.IsCurrentActRobbed(state);

		if (!isFreeShop && actAlreadyRobbed)
		{
			HideMerchantForRobbedAct(__instance);
			return;
		}

		if (isFreeShop)
		{
			Log.Info($"[{Entry.ModId}] 已进入免费商店（0 元任拿）");
			Callable.From(() => NativeBubbleHelper.ShowMerchantBubble(ShopHeistText.FreeShopEnteredBubble())).CallDeferred();
			return;
		}

		AttachMerchantPokeListener(__instance);
	}

	private static void HideMerchantForRobbedAct(NStandardMerchantRoom room)
	{
		NMerchantButton? button = room.MerchantButton;
		if (button != null && GodotObject.IsInstanceValid(button))
		{
			button.Visible = false;
			button.MouseFilter = Control.MouseFilterEnum.Ignore;
			button.Disable();
		}

		Log.Info($"[{Entry.ModId}] 本层已抢劫过商人，本商店不再出现商人");
		Callable.From(() => NativeBubbleHelper.ShowMerchantBubble(ShopHeistText.ActAlreadyRobbedBubble(), 3.5)).CallDeferred();
	}

	private static void AttachMerchantPokeListener(NStandardMerchantRoom room)
	{
		NMerchantButton? button = room.MerchantButton;
		if (button == null || !GodotObject.IsInstanceValid(button))
		{
			return;
		}

		if (button.HasMeta(PokeListenerMeta))
		{
			return;
		}

		button.SetMeta(PokeListenerMeta, true);

		// 监听原生右键点击商人（不打开货架，可以快速连点商人挑衅触发抢劫弹窗）
		button.Connect(
			NClickableControl.SignalName.MousePressed,
			Callable.From<InputEvent>(ev =>
			{
				if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
				{
					RobMerchantController.OnMerchantPoked(suppressShopOpenBubbleIfThreshold: true);
				}
			}));

		// 同时监听原版左键打开商店信号：反复打开/关闭再狂点商人同样触发警告与抢劫弹窗
		button.Connect(
			NMerchantButton.SignalName.MerchantOpened,
			Callable.From<NMerchantButton>(_ =>
			{
				RobMerchantController.OnMerchantPoked(suppressShopOpenBubbleIfThreshold: false);
			}));
	}
}

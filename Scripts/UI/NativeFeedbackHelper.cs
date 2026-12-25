using Godot;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;

namespace ShopHeist.UI;

/// <summary>
/// 集中管理游戏本体 FMOD 音效（<see cref="SfxCmd"/>）、屏幕震动（<see cref="NGame.ScreenRumble"/>）
/// 以及原版商店节点物理反馈（商人手指向商品、槽位抖动、商人受戳弹跳），确保手感与塔 2 原生事件一致。
/// </summary>
internal static class NativeFeedbackHelper
{
	// 均核验自 STS2 本体 C# 源码的真实 FMOD 事件路径
	private const string SfxUiHover = "event:/sfx/ui/clicks/ui_hover";
	private const string SfxUiClick = "event:/sfx/ui/clicks/ui_click";
	private const string SfxGoldSmall = "event:/sfx/ui/gold/gold_1";
	private const string SfxGoldMedium = "event:/sfx/ui/gold/gold_2";
	private const string SfxMerchantThankYou = "event:/sfx/npcs/merchant/merchant_thank_yous";
	private const string SfxMerchantDisappointment = "event:/sfx/npcs/merchant/merchant_dissapointment";
	private const string SfxReverseMerchantLaugh = "event:/sfx/npcs/reverse_merchant/reverse_merchant_laugh";

	public static void PlayDiceTick() => TryPlaySfx(SfxUiHover);

	public static void PlayDieBounce(float strength)
	{
		TryPlaySfx(strength >= 0.75f ? SfxUiClick : SfxUiHover);
	}

	public static void PlayDiceLock() => TryPlaySfx(SfxUiClick);

	public static void PlayStealSuccess()
	{
		TryPlaySfx(SfxGoldMedium);
		TryPlaySfx(SfxMerchantThankYou);
	}

	public static void PlayStealFined()
	{
		TryPlaySfx(SfxMerchantDisappointment);
		TryPlaySfx(SfxGoldSmall);
		TryRumble(ShakeStrength.Weak, ShakeDuration.Short);
	}

	public static void PlayMerchantEnraged()
	{
		TryPlaySfx(SfxReverseMerchantLaugh);
		TryRumble(ShakeStrength.Medium, ShakeDuration.Normal);
	}

	public static void PlayMerchantPoke(int currentPoke, int threshold)
	{
		TryPlaySfx(currentPoke >= threshold - 1 ? SfxMerchantDisappointment : SfxUiClick);
		TryRumble(
			currentPoke >= threshold - 1 ? ShakeStrength.Weak : ShakeStrength.VeryWeak,
			ShakeDuration.Short);
		BounceMerchantButton();
	}

	public static void PointMerchantHandAt(NMerchantSlot? slot)
	{
		try
		{
			NMerchantInventory? inventory = NMerchantRoom.Instance?.Inventory;
			if (inventory == null || !GodotObject.IsInstanceValid(inventory) || !inventory.IsOpen)
			{
				return;
			}

			if (slot != null && GodotObject.IsInstanceValid(slot))
			{
				inventory.MerchantHand?.PointAtTarget(slot, slot.MerchantHandOffset);
			}
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 驱动商人手指指向失败: {e.Message}");
		}
	}

	public static void ShakeSlotOnFail(NMerchantSlot? slot)
	{
		if (slot == null || !GodotObject.IsInstanceValid(slot))
		{
			return;
		}

		try
		{
			float originX = slot.Position.X;
			Tween tween = slot.CreateTween();
			tween.TweenProperty(slot, "position:x", originX - 10f, 0.05);
			tween.TweenProperty(slot, "position:x", originX + 10f, 0.06);
			tween.TweenProperty(slot, "position:x", originX - 7f, 0.06);
			tween.TweenProperty(slot, "position:x", originX + 5f, 0.05);
			tween.TweenProperty(slot, "position:x", originX, 0.06);
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 槽位抖动异常: {e.Message}");
		}
	}

	private static void BounceMerchantButton()
	{
		try
		{
			NMerchantButton? button = NMerchantRoom.Instance?.MerchantButton;
			if (button == null || !GodotObject.IsInstanceValid(button))
			{
				return;
			}

			button.PivotOffset = button.Size * 0.5f;
			Tween tween = button.CreateTween();
			tween.TweenProperty(button, "scale", new Vector2(1.06f, 0.94f), 0.06)
				.SetEase(Tween.EaseType.Out)
				.SetTrans(Tween.TransitionType.Quad);
			tween.TweenProperty(button, "scale", Vector2.One, 0.16)
				.SetEase(Tween.EaseType.Out)
				.SetTrans(Tween.TransitionType.Elastic);
		}
		catch
		{
			// 视觉反馈失败不影响主流程
		}
	}

	private static void TryPlaySfx(string eventPath)
	{
		try
		{
			SfxCmd.Play(eventPath);
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 播放原生音效 {eventPath} 失败: {e.Message}");
		}
	}

	private static void TryRumble(ShakeStrength strength, ShakeDuration duration)
	{
		try
		{
			NGame.Instance?.ScreenRumble(strength, duration, RumbleStyle.Rumble);
		}
		catch
		{
			// 忽略无震动目标时的异常
		}
	}
}

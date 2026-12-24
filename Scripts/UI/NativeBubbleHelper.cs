using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using MegaCrit.Sts2.Core.Nodes.Vfx.Utilities;
using MegaCrit.Sts2.Core.Random;
using ShopHeist.Config;

namespace ShopHeist.UI;

/// <summary>
/// 完全复用游戏本体商人气泡：
/// - 打开地毯购买界面（<see cref="NMerchantInventory"/>）时，直接驱动原版 <see cref="NMerchantDialogue"/> 节点播放台词；
/// - 处于商店房间界面（<see cref="NMerchantRoom"/>）时，调用原版 <see cref="NSpeechBubbleVfx.Create"/> 在商人身旁弹出气泡。
/// </summary>
internal static class NativeBubbleHelper
{
	private static readonly FieldInfo? InventoryDialogueField =
		AccessTools.Field(typeof(NMerchantInventory), "_merchantDialogue");

	private static readonly FieldInfo? DialogueLabelField =
		AccessTools.Field(typeof(NMerchantDialogue), "_label");

	private static readonly FieldInfo? DialogueBoxField =
		AccessTools.Field(typeof(NMerchantDialogue), "_dialogueBox");

	private static readonly FieldInfo? DialogueBubbleField =
		AccessTools.Field(typeof(NMerchantDialogue), "_bubble");

	private static readonly FieldInfo? DialogueTweenField =
		AccessTools.Field(typeof(NMerchantDialogue), "_tween");

	private static NSpeechBubbleVfx? _lastRoomBubble;

	public static void ShowMerchantBubble(string text, double? durationSeconds = null)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			return;
		}

		NMerchantRoom? room = NMerchantRoom.Instance;
		if (room == null || !GodotObject.IsInstanceValid(room))
		{
			return;
		}

		// 若商店货架面板已打开，优先走货架顶部的原版 NMerchantDialogue 气泡
		if (room.Inventory is { IsOpen: true } inventory && TryShowOnInventoryDialogue(inventory, text))
		{
			return;
		}

		ShowOnMerchantRoom(room, text, durationSeconds ?? ShopHeistSettings.Current.BubbleDurationSeconds);
	}

	private static bool TryShowOnInventoryDialogue(NMerchantInventory inventory, string text)
	{
		try
		{
			if (InventoryDialogueField?.GetValue(inventory) is not NMerchantDialogue dialogue
			    || !GodotObject.IsInstanceValid(dialogue))
			{
				return false;
			}

			if (DialogueLabelField?.GetValue(dialogue) is not MegaRichTextLabel label
			    || DialogueBoxField?.GetValue(dialogue) is not Node2D dialogueBox
			    || DialogueBubbleField?.GetValue(dialogue) is not Sprite2D bubble)
			{
				return false;
			}

			label.Text = "[fly_in]" + text + "[/fly_in]";
			dialogue.Modulate = StsColors.transparentWhite;
			dialogue.Position = new Vector2(Rng.Chaotic.NextFloat(450f, 1450f), dialogue.Position.Y);

			if (DialogueTweenField?.GetValue(dialogue) is Tween oldTween && GodotObject.IsInstanceValid(oldTween))
			{
				oldTween.Kill();
			}

			// 复用原版 NMerchantDialogue.ShowRandom 的完全一致缓动曲线与停留动画
			Tween tween = dialogue.CreateTween().SetParallel();
			tween.TweenProperty(dialogue, "modulate:a", 1f, 0.25);
			tween.TweenProperty(dialogue, "scale", Vector2.One, 0.25)
				.SetEase(Tween.EaseType.Out)
				.SetTrans(Tween.TransitionType.Back);
			tween.TweenProperty(label, "visible_ratio", 1f, 0.4).From(0f);
			tween.TweenProperty(bubble, "scale", new Vector2(0.75f, 0.75f), 0.5)
				.From(new Vector2(0.25f, 0.25f))
				.SetEase(Tween.EaseType.Out)
				.SetTrans(Tween.TransitionType.Expo);
			tween.TweenProperty(dialogueBox, "position:y", 0f, 0.5)
				.From(-80f)
				.SetEase(Tween.EaseType.Out)
				.SetTrans(Tween.TransitionType.Back);
			tween.Chain();
			tween.TweenInterval(Math.Max(1.2, ShopHeistSettings.Current.BubbleDurationSeconds - 0.8));
			tween.Chain();
			tween.TweenProperty(dialogue, "modulate:a", 0f, 0.5)
				.SetEase(Tween.EaseType.Out)
				.SetTrans(Tween.TransitionType.Sine);

			DialogueTweenField?.SetValue(dialogue, tween);
			return true;
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 使用原版 NMerchantDialogue 播放气泡失败，回退至 NSpeechBubbleVfx: {e.Message}");
			return false;
		}
	}

	private static void ShowOnMerchantRoom(NMerchantRoom room, string text, double duration)
	{
		try
		{
			NMerchantButton? merchantButton = room.MerchantButton;
			Vector2 position = merchantButton != null && GodotObject.IsInstanceValid(merchantButton)
				? merchantButton.GlobalPosition + merchantButton.Size.X * Vector2.Left
				: room.GetGlobalRect().GetCenter();

			NSpeechBubbleVfx? bubble = NSpeechBubbleVfx.Create(
				text,
				DialogueSide.Right,
				position,
				duration,
				VfxColor.Blue);

			if (bubble == null)
			{
				return;
			}

			if (_lastRoomBubble != null && GodotObject.IsInstanceValid(_lastRoomBubble))
			{
				_lastRoomBubble.QueueFree();
			}

			_lastRoomBubble = bubble;
			Node parent = merchantButton?.GetParent() ?? room;
			parent.AddChild(bubble);
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 创建原版 NSpeechBubbleVfx 失败: {e.Message}");
		}
	}
}

using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using ShopHeist.Config;
using ShopHeist.Localization;
using ShopHeist.State;
using ShopHeist.UI;

namespace ShopHeist.Rob;

/// <summary>
/// 监听玩家频繁点击商人（无任何多余外挂按钮，完全依托原版 NMerchantButton 与原版气泡/弹窗）：
/// - 在商店房间内连续频繁右键点击商人，或反复点击商人打开/挑衅，都会累计激怒次数；
/// - 每次点击由商人冒出原版 NSpeechBubbleVfx 警告；
/// - 达到阈值后弹出原版 NVerticalPopup 确认框“是否抢劫商人？”（联机则发起全队投票）。
/// </summary>
internal static class RobMerchantController
{
	private static int _pokeCount;
	private static ulong _lastPokeTimeMs;
	private static (int Act, int Col, int Row) _lastShopCoord = (-1, -1, -1);

	public static void ResetForShop(RunState state)
	{
		MapCoord? coord = state.CurrentMapCoord;
		var key = (state.CurrentActIndex, coord?.col ?? -1, coord?.row ?? -1);
		if (_lastShopCoord != key)
		{
			_lastShopCoord = key;
			_pokeCount = 0;
			_lastPokeTimeMs = 0;
		}
	}

	/// <summary>记录一次点击/戳商人事件，由 NMerchantButton 的原生输入信号触发。</summary>
	public static void OnMerchantPoked(bool suppressShopOpenBubbleIfThreshold)
	{
		if (!ShopHeistSettings.Current.EnableDirectRobbery)
		{
			return;
		}

		RunState? state = RunManager.Instance?.DebugOnlyGetState();
		if (state == null || state.CurrentRoom is not MerchantRoom)
		{
			return;
		}

		if (ShopHeistRunData.IsCurrentActRobbed(state) || ShopHeistRunData.IsFreeShopHere(state))
		{
			return;
		}

		CurrentShopTracker tracker = ShopSessionState.GetOrCreateShopTracker(state);
		if (tracker.CombatTriggered)
		{
			return;
		}

		ResetForShop(state);

		ulong nowMs = Time.GetTicksMsec();
		ulong windowMs = (ulong)Math.Max(3, ShopHeistSettings.Current.MerchantPokeWindowSeconds) * 1000UL;
		if (_lastPokeTimeMs != 0 && nowMs - _lastPokeTimeMs > windowMs)
		{
			_pokeCount = 0;
		}

		_lastPokeTimeMs = nowMs;
		_pokeCount++;

		int threshold = Math.Max(2, ShopHeistSettings.Current.MerchantPokeThreshold);
		Log.Info($"[{Entry.ModId}] 频繁点击商人计数：{_pokeCount}/{threshold}");

		if (_pokeCount < threshold)
		{
			// 第 1 次左键开店不打扰正常逛店；从第 2 次开始或右键戳商人立刻给出原版气泡 + 原生音效 + 弹跳反馈
			if (suppressShopOpenBubbleIfThreshold || _pokeCount >= 2)
			{
				NativeFeedbackHelper.PlayMerchantPoke(_pokeCount, threshold);
				string warning = ShopHeistText.GetMerchantPokeWarning(_pokeCount - 1);
				NativeBubbleHelper.ShowMerchantBubble(warning);
			}
			return;
		}

		NativeFeedbackHelper.PlayMerchantPoke(threshold, threshold);
		_pokeCount = 0;
		OpenRobConfirmPopup(state);
	}

	private static void OpenRobConfirmPopup(RunState state)
	{
		if (state.CurrentMapCoord is not MapCoord coord)
		{
			return;
		}

		bool isCoop = state.Players.Count > 1;
		var payload = new RobVotePayload
		{
			ActIndex = state.CurrentActIndex,
			Col = coord.col,
			Row = coord.row,
			Kind = RobVoteActionKind.Propose
		};

		NativePopupHelper.ShowConfirm(
			ShopHeistText.RobConfirmTitle(),
			ShopHeistText.RobConfirmBody(isCoop, state.CurrentActIndex + 1),
			onConfirm: () => SendVote(payload),
			onCancel: static () => NativeBubbleHelper.ShowMerchantBubble(ShopHeistText.RobCancelledSelfBubble()));
	}

	public static void ShowTeammateVotePopup(string proposerName, RobVotePayload proposePayload, int approvedCount, int totalPlayers)
	{
		var approvePayload = new RobVotePayload
		{
			ActIndex = proposePayload.ActIndex,
			Col = proposePayload.Col,
			Row = proposePayload.Row,
			Kind = RobVoteActionKind.Approve
		};

		var rejectPayload = new RobVotePayload
		{
			ActIndex = proposePayload.ActIndex,
			Col = proposePayload.Col,
			Row = proposePayload.Row,
			Kind = RobVoteActionKind.Reject
		};

		NativePopupHelper.ShowConfirm(
			ShopHeistText.RobTeammateVoteTitle(),
			ShopHeistText.RobTeammateVoteBody(proposerName, approvedCount, totalPlayers),
			onConfirm: () => SendVote(approvePayload),
			onCancel: () => SendVote(rejectPayload));
	}

	private static void SendVote(RobVotePayload payload)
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
			queued = RobVoteNetAction.Request(runManager, payload);
		}
		catch (Exception e)
		{
			Log.Error($"[{Entry.ModId}] 抢劫投票动作入队异常: {e}");
		}

		if (!queued)
		{
			Player? me = LocalContext.GetMe(state);
			if (me != null)
			{
				Log.Warn($"[{Entry.ModId}] 抢劫投票动作入队失败，回退本地执行");
				RobVoteNetAction.ExecuteLocalFallback(me, payload);
			}
		}
	}
}

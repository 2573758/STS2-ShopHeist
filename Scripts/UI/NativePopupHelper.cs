using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.ScreenContext;

namespace ShopHeist.UI;

/// <summary>
/// 完全复用游戏本体 <c>ui/vertical_popup</c>（<see cref="NVerticalPopup"/>）与
/// <see cref="NModalContainer"/> 的确认弹窗包装器，视觉、字体、按钮音效和动效与原版完全一致。
/// </summary>
public partial class NShopHeistConfirmPopup : Control, IScreenContext
{
	private NVerticalPopup? _popup;
	private Action? _onConfirm;
	private Action? _onCancel;
	private string _title = string.Empty;
	private string _body = string.Empty;

	public Control? DefaultFocusedControl => null;

	public static NShopHeistConfirmPopup? Create(string title, string body, Action onConfirm, Action onCancel)
	{
		string path = SceneHelper.GetScenePath("ui/vertical_popup");
		PackedScene? scene = ResourceLoader.Load<PackedScene>(path);
		if (scene == null)
		{
			Log.Warn($"[{Entry.ModId}] 无法加载原生弹窗场景: {path}");
			return null;
		}

		NVerticalPopup? popup;
		try
		{
			popup = scene.Instantiate<NVerticalPopup>();
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 实例化 NVerticalPopup 失败: {e.Message}");
			return null;
		}

		if (popup == null)
		{
			return null;
		}

		var wrapper = new NShopHeistConfirmPopup
		{
			Name = "ShopHeistNativePopup",
			_popup = popup,
			_title = title,
			_body = body,
			_onConfirm = onConfirm,
			_onCancel = onCancel
		};

		wrapper.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		wrapper.MouseFilter = MouseFilterEnum.Stop;
		wrapper.AddChild(popup);
		return wrapper;
	}

	public override void _Ready()
	{
		if (_popup == null)
		{
			return;
		}

		_popup.SetText(_title, _body);
		_popup.InitYesButton(
			new LocString("main_menu_ui", "GENERIC_POPUP.confirm"),
			_ =>
			{
				NativePopupHelper.ClearActiveReference(this);
				_onConfirm?.Invoke();
			});
		_popup.InitNoButton(
			new LocString("main_menu_ui", "GENERIC_POPUP.cancel"),
			_ =>
			{
				NativePopupHelper.ClearActiveReference(this);
				_onCancel?.Invoke();
			});
	}

	public override void _ExitTree()
	{
		NativePopupHelper.ClearActiveReference(this);
		if (_popup != null)
		{
			_popup.DisconnectSignals();
			_popup.DisconnectHotkeys();
		}
	}
}

/// <summary>统一管理本 Mod 的原生模态弹窗，防止重复叠加并在联机状态变化时及时关闭。</summary>
internal static class NativePopupHelper
{
	private static NShopHeistConfirmPopup? _activePopup;

	public static bool ShowConfirm(string title, string body, Action onConfirm, Action onCancel)
	{
		NModalContainer? modal = NModalContainer.Instance;
		if (modal == null)
		{
			Log.Warn($"[{Entry.ModId}] 找不到 NModalContainer，无法打开原生弹窗");
			return false;
		}

		if (modal.OpenModal != null)
		{
			// 如果当前打开的是本 Mod 的旧弹窗，先关闭替换；若是原版弹窗则不打扰
			if (_activePopup != null && ReferenceEquals(modal.OpenModal, _activePopup))
			{
				CloseActiveModPopup();
			}
			else
			{
				Log.Warn($"[{Entry.ModId}] 已有其他原生弹窗打开，忽略本次弹窗请求");
				return false;
			}
		}

		NShopHeistConfirmPopup? popup = NShopHeistConfirmPopup.Create(title, body, onConfirm, onCancel);
		if (popup == null)
		{
			return false;
		}

		_activePopup = popup;
		modal.Add(popup);
		return true;
	}

	public static void CloseActiveModPopup()
	{
		if (_activePopup == null)
		{
			return;
		}

		NShopHeistConfirmPopup popup = _activePopup;
		_activePopup = null;

		try
		{
			if (GodotObject.IsInstanceValid(popup))
			{
				if (NModalContainer.Instance != null && ReferenceEquals(NModalContainer.Instance.OpenModal, popup))
				{
					NModalContainer.Instance.Clear();
				}
				else
				{
					popup.QueueFree();
				}
			}
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 关闭弹窗异常: {e.Message}");
		}
	}

	internal static void ClearActiveReference(NShopHeistConfirmPopup popup)
	{
		if (ReferenceEquals(_activePopup, popup))
		{
			_activePopup = null;
		}
	}
}

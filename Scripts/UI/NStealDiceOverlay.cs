using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using ShopHeist.Config;

namespace ShopHeist.UI;

/// <summary>骰子动画的最终判定结果形态。</summary>
internal enum DiceVerdictKind
{
	Success = 0,
	Fined = 1,
	CombatTriggered = 2
}

/// <summary>传给原生骰子动画浮层的完整展示参数。</summary>
internal sealed record StealDiceVisualRequest(
	string ActorName,
	string ItemName,
	int FinalRoll,
	int TargetChance,
	DiceVerdictKind Verdict,
	string VerdictHeadline,
	string VerdictSubline,
	bool CompactCoopMode);

/// <summary>
/// 100% 贴合《杀戮尖塔 2》本体视觉语言的 D100 尖塔黄铜圣物骰子动画浮层（纯矢量绘制，无需 .pck）：
/// - 自动克隆当前场景里原版 <see cref="MegaLabel"/> 的字体与描边，保持与塔 2 原生 UI 完全一致；
/// - 4 阶段演出：弹性入场 → 指数减速滚动 + 概率进度条游标 + 原版 tick 音效 → 差值 ≤5 时触发极限悬念停顿 → 结算爆发（光环/粒子/音效/震屏）；
/// - 联机时支持紧凑顶部播报模式（<c>CompactCoopMode</c>），队友偷窃不遮挡本地逛店，但一旦触发开战则全屏高亮演出；
/// - 落地后点击屏幕可跳过剩余停留时间。
/// </summary>
public partial class NStealDiceOverlay : Control
{
	private const float FullDurationNormal = 1.15f;
	private const float FullDurationFast = 0.62f;
	private const float HoldDurationNormal = 0.85f;
	private const float HoldDurationFast = 0.45f;

	private static readonly Color PanelBg = new("161A22EE");
	private const float PanelRadius = 14f;

	private StealDiceVisualRequest _request = null!;
	private TaskCompletionSource<bool> _completion = new();

	private ColorRect? _backdrop;
	private PanelContainer? _cardFrame;
	private SpireDieCanvas? _dieCanvas;
	private Label? _headerLabel;
	private Label? _targetLabel;
	private Label? _verdictLabel;
	private Label? _sublineLabel;

	private float _rollDuration;
	private float _holdDuration;
	private float _elapsed;
	private int _lastTickBucket = -1;
	private int _displayedNumber = 50;
	private bool _nearMissSuspense;
	private bool _settled;
	private bool _closing;

	/// <summary>播放一次完整的骰子掷骰动画，结算落地并返回（或被玩家点击快进）。</summary>
	public static Task PlayAsync(StealDiceVisualRequest request)
	{
		ShopHeistConfig cfg = ShopHeistSettings.Current;
		if (!cfg.EnableDiceAnimation)
		{
			return Task.CompletedTask;
		}

		if (request.CompactCoopMode && !cfg.ShowTeammateDiceOverlay && request.Verdict != DiceVerdictKind.CombatTriggered)
		{
			return Task.CompletedTask;
		}

		Node? host = ResolveOverlayHost();
		if (host == null || !GodotObject.IsInstanceValid(host))
		{
			return Task.CompletedTask;
		}

		var overlay = new NStealDiceOverlay
		{
			Name = "ShopHeistDiceOverlay",
			_request = request,
			_rollDuration = cfg.FastDiceAnimation ? FullDurationFast : FullDurationNormal,
			_holdDuration = cfg.FastDiceAnimation ? HoldDurationFast : HoldDurationNormal,
			_nearMissSuspense = Math.Abs(request.FinalRoll - request.TargetChance) <= 5
		};

		host.AddChild(overlay);
		return overlay._completion.Task;
	}

	private static Node? ResolveOverlayHost()
	{
		if (NMerchantRoom.Instance is { } room && GodotObject.IsInstanceValid(room))
		{
			return room;
		}

		return NGame.Instance;
	}

	public override void _Ready()
	{
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		ZIndex = 120;
		MouseFilter = _request.CompactCoopMode ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;

		Font? gameFont = FindGameFont(GetTree()?.CurrentScene ?? GetParent());

		if (!_request.CompactCoopMode)
		{
			_backdrop = new ColorRect
			{
				Color = new Color(0f, 0f, 0f, 0f),
				MouseFilter = MouseFilterEnum.Stop
			};
			_backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			AddChild(_backdrop);
		}

		BuildCardPanel(gameFont);
		PlayEntranceAnimation();
	}

	public override void _GuiInput(InputEvent @event)
	{
		// 结算数字锁定后，允许玩家左键点击立刻结束停留，不拖沓节奏
		if (_settled && !_closing && @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
		{
			AcceptEvent();
			BeginClose();
		}
	}

	public override void _Process(double delta)
	{
		if (_closing)
		{
			return;
		}

		float dt = (float)delta;
		_elapsed += dt;

		float suspenseBonus = _nearMissSuspense ? 0.22f : 0f;
		float totalRollTime = _rollDuration + suspenseBonus;

		if (!_settled)
		{
			float t = Mathf.Clamp(_elapsed / totalRollTime, 0f, 1f);
			// 指数缓出，越接近落地翻转越慢，制造真实物理骰子减速感
			float eased = 1f - Mathf.Pow(1f - t, 3.2f);

			// 一共约 18 次离散跳字；末段若触发极限险情会拉长最后两帧
			int totalTicks = _request.CompactCoopMode ? 12 : 18;
			int bucket = Mathf.Clamp((int)(eased * totalTicks), 0, totalTicks);

			if (bucket != _lastTickBucket && bucket < totalTicks)
			{
				_lastTickBucket = bucket;
				if (_nearMissSuspense && bucket >= totalTicks - 2)
				{
					// 极限悬念：最后两跳在目标阈值附近来回摇摆
					int offset = bucket == totalTicks - 2 ? (_request.FinalRoll <= _request.TargetChance ? 2 : -2) : 0;
					_displayedNumber = Math.Clamp(_request.TargetChance + offset, 1, 100);
				}
				else
				{
					_displayedNumber = ComputeVisualTickNumber(bucket, _request.FinalRoll);
				}

				if (!_request.CompactCoopMode)
				{
					NativeFeedbackHelper.PlayDiceTick();
				}
			}

			float wobbleAngle = Mathf.Sin(_elapsed * 26f) * (1f - eased) * 0.28f;
			float bounceY = Mathf.Abs(Mathf.Sin(_elapsed * 16f)) * (1f - eased) * -14f;
			_dieCanvas?.UpdateRollState(
				number: _displayedNumber,
				targetChance: _request.TargetChance,
				tiltRadians: wobbleAngle,
				offsetY: bounceY,
				settled: false,
				verdict: _request.Verdict,
				pulseTime: 0f);

			if (_elapsed >= totalRollTime)
			{
				LockVerdict();
			}
		}
		else
		{
			float postTime = _elapsed - totalRollTime;
			_dieCanvas?.UpdateRollState(
				number: _request.FinalRoll,
				targetChance: _request.TargetChance,
				tiltRadians: 0f,
				offsetY: 0f,
				settled: true,
				verdict: _request.Verdict,
				pulseTime: postTime);

			if (postTime >= _holdDuration)
			{
				BeginClose();
			}
		}
	}

	private void BuildCardPanel(Font? gameFont)
	{
		bool compact = _request.CompactCoopMode;
		float width = compact ? 420f : 490f;

		_cardFrame = new PanelContainer
		{
			CustomMinimumSize = new Vector2(width, 0f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		_cardFrame.AddThemeStyleboxOverride("panel", BuildNativePanelStyle(StsColors.gold));

		var margin = new MarginContainer();
		margin.AddThemeConstantOverride("margin_left", compact ? 20 : 28);
		margin.AddThemeConstantOverride("margin_right", compact ? 20 : 28);
		margin.AddThemeConstantOverride("margin_top", compact ? 14 : 22);
		margin.AddThemeConstantOverride("margin_bottom", compact ? 16 : 24);
		_cardFrame.AddChild(margin);

		var vbox = new VBoxContainer();
		vbox.AddThemeConstantOverride("separation", compact ? 8 : 12);
		margin.AddChild(vbox);

		_headerLabel = CreateStyledLabel(
			text: _request.ItemName,
			fontSize: compact ? 22 : 28,
			color: StsColors.gold,
			font: gameFont);
		vbox.AddChild(_headerLabel);

		_targetLabel = CreateStyledLabel(
			text: $"{_request.ActorName}  ·  D100 ≤ {_request.TargetChance} ({_request.TargetChance}%)",
			fontSize: compact ? 17 : 20,
			color: StsColors.cream,
			font: gameFont);
		vbox.AddChild(_targetLabel);

		_dieCanvas = new SpireDieCanvas
		{
			CustomMinimumSize = new Vector2(width - (compact ? 40f : 56f), compact ? 140f : 210f),
			MouseFilter = MouseFilterEnum.Ignore
		};
		_dieCanvas.Configure(gameFont, compact);
		vbox.AddChild(_dieCanvas);

		_verdictLabel = CreateStyledLabel(
			text: "...",
			fontSize: compact ? 22 : 28,
			color: StsColors.cream,
			font: gameFont);
		_verdictLabel.Modulate = StsColors.transparentWhite;
		vbox.AddChild(_verdictLabel);

		_sublineLabel = CreateStyledLabel(
			text: _request.VerdictSubline,
			fontSize: compact ? 16 : 19,
			color: StsColors.lightGray,
			font: gameFont);
		_sublineLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_sublineLabel.Modulate = StsColors.transparentWhite;
		vbox.AddChild(_sublineLabel);

		// 定位：主视角居中悬浮，联机队友观战模式置于屏幕上方不遮挡地毯货架
		var center = new CenterContainer
		{
			MouseFilter = MouseFilterEnum.Ignore
		};
		center.SetAnchorsAndOffsetsPreset(compact ? LayoutPreset.TopWide : LayoutPreset.FullRect);
		if (compact)
		{
			center.OffsetTop = 28f;
		}
		center.AddChild(_cardFrame);
		AddChild(center);
	}

	private void PlayEntranceAnimation()
	{
		if (_backdrop != null)
		{
			Tween bgTween = CreateTween();
			bgTween.TweenProperty(_backdrop, "color:a", 0.52f, 0.22);
		}

		if (_cardFrame != null)
		{
			_cardFrame.Modulate = StsColors.transparentWhite;
			_cardFrame.Scale = new Vector2(0.84f, 0.84f);
			Callable.From(() =>
			{
				if (_cardFrame == null || !GodotObject.IsInstanceValid(_cardFrame))
				{
					return;
				}

				_cardFrame.PivotOffset = _cardFrame.Size * 0.5f;
				Tween tween = CreateTween().SetParallel();
				tween.TweenProperty(_cardFrame, "modulate:a", 1f, 0.2);
				tween.TweenProperty(_cardFrame, "scale", Vector2.One, 0.28)
					.SetEase(Tween.EaseType.Out)
					.SetTrans(Tween.TransitionType.Back);
			}).CallDeferred();
		}
	}

	private void LockVerdict()
	{
		_settled = true;
		_displayedNumber = _request.FinalRoll;

		Color accent = _request.Verdict switch
		{
			DiceVerdictKind.Success => StsColors.green,
			DiceVerdictKind.Fined => StsColors.orange,
			_ => StsColors.red
		};

		if (_cardFrame != null)
		{
			_cardFrame.AddThemeStyleboxOverride("panel", BuildNativePanelStyle(accent));
			_cardFrame.PivotOffset = _cardFrame.Size * 0.5f;
			Tween punch = CreateTween();
			punch.TweenProperty(_cardFrame, "scale", new Vector2(1.05f, 1.05f), 0.08)
				.SetEase(Tween.EaseType.Out);
			punch.TweenProperty(_cardFrame, "scale", Vector2.One, 0.2)
				.SetEase(Tween.EaseType.Out)
				.SetTrans(Tween.TransitionType.Elastic);
		}

		if (_verdictLabel != null)
		{
			_verdictLabel.Text = _request.VerdictHeadline;
			_verdictLabel.AddThemeColorOverride("font_color", accent);
			Tween textTween = CreateTween().SetParallel();
			textTween.TweenProperty(_verdictLabel, "modulate:a", 1f, 0.16);
			if (_sublineLabel != null)
			{
				textTween.TweenProperty(_sublineLabel, "modulate:a", 1f, 0.22);
			}
		}

		// 按结果播放原生音效与震屏
		switch (_request.Verdict)
		{
			case DiceVerdictKind.Success:
				NativeFeedbackHelper.PlayDiceLock();
				break;
			case DiceVerdictKind.Fined:
				NativeFeedbackHelper.PlayStealFined();
				break;
			case DiceVerdictKind.CombatTriggered:
				NativeFeedbackHelper.PlayMerchantEnraged();
				break;
		}
	}

	private void BeginClose()
	{
		if (_closing)
		{
			return;
		}

		_closing = true;
		Tween tween = CreateTween().SetParallel();
		if (_backdrop != null)
		{
			tween.TweenProperty(_backdrop, "color:a", 0f, 0.18);
		}

		if (_cardFrame != null)
		{
			tween.TweenProperty(_cardFrame, "modulate:a", 0f, 0.18);
			tween.TweenProperty(_cardFrame, "scale", new Vector2(0.92f, 0.92f), 0.18);
		}

		tween.Chain().TweenCallback(Callable.From(() =>
		{
			_completion.TrySetResult(true);
			if (GodotObject.IsInstanceValid(this))
			{
				QueueFree();
			}
		}));
	}

	public override void _ExitTree()
	{
		_completion.TrySetResult(true);
	}

	private static int ComputeVisualTickNumber(int bucket, int salt)
	{
		// 伪随机视觉滚动序列（不碰游戏 RNG），每次滚动都有明显跳动感
		uint x = (uint)((bucket + 1) * 73856093 ^ (salt * 19349663));
		x ^= x << 13;
		x ^= x >> 17;
		x ^= x << 5;
		return (int)(x % 100U) + 1;
	}

	private static StyleBoxFlat BuildNativePanelStyle(Color borderColor)
	{
		var style = new StyleBoxFlat
		{
			BgColor = PanelBg,
			BorderColor = borderColor,
			ShadowColor = new Color(0f, 0f, 0f, 0.65f),
			ShadowSize = 14,
			ShadowOffset = new Vector2(0f, 6f)
		};
		style.SetBorderWidthAll(3);
		style.SetCornerRadiusAll((int)PanelRadius);
		return style;
	}

	private static Label CreateStyledLabel(string text, int fontSize, Color color, Font? font)
	{
		var label = new Label
		{
			Text = text,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center
		};
		if (font != null)
		{
			label.AddThemeFontOverride("font", font);
		}

		label.AddThemeFontSizeOverride("font_size", fontSize);
		label.AddThemeColorOverride("font_color", color);
		label.AddThemeColorOverride("font_outline_color", Colors.Black);
		label.AddThemeConstantOverride("outline_size", 6);
		return label;
	}

	private static Font? FindGameFont(Node? root)
	{
		if (root == null)
		{
			return null;
		}

		try
		{
			MegaLabel? sample = FindFirstMegaLabel(root);
			return sample?.GetThemeFont("font", "Label");
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 读取原版字体失败: {e.Message}");
			return null;
		}
	}

	private static MegaLabel? FindFirstMegaLabel(Node node)
	{
		foreach (Node child in node.GetChildren())
		{
			if (child is MegaLabel megaLabel)
			{
				return megaLabel;
			}

			MegaLabel? deep = FindFirstMegaLabel(child);
			if (deep != null)
			{
				return deep;
			}
		}

		return null;
	}
}

using System.Threading.Tasks;
using Godot;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using ShopHeist.Config;
using ShopHeist.Localization;
using static ShopHeist.UI.SpireMath3D;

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
/// 暗黑奇幻圣物风格的 3D / 2D 骰子演出浮层：
/// - 默认渲染双层倒角黄铜 × 黑曜石 3D 二十面骰或 3D 双百分骰（十位先落、个位定生死），也可在设置里切换回 2D 经典版；
/// - 完整物理侧抛轨迹 + 三段衰减弹跳 + 地毯扬尘 + 原生 FMOD 撞击/金币/狂笑音效 + 落地旋转金币与金翠星火；
/// - 落地后左键点击屏幕即可快进关闭，不拖慢刷图节奏。
/// </summary>
public partial class NStealDiceOverlay : Control
{
	private const float HoldDurationNormal = 0.95f;
	private const float HoldDurationFast = 0.48f;

	private StealDiceVisualRequest _request = null!;
	private readonly TaskCompletionSource<bool> _completion = new();

	private ColorRect? _backdrop;
	private Control? _stageHost;
	private SpireDieCanvas? _dieCanvas;

	private string _style = ShopHeistConfig.DiceStyle3DD20;
	private bool _fastMode;
	private float _holdDuration;

	private readonly List<DieRenderBody> _dice = new();
	private float _elapsed;
	private float _postSettleElapsed;
	private float _needleValue = 50f;
	private float _needleVel;
	private float _glintSweep = -0.6f;

	// Classic 2D 跳字状态
	private float _classicRollDuration = 1.15f;
	private int _classicLastBucket = -1;
	private int _classicDisplayedNumber = 50;
	private bool _nearMissSuspense;

	private bool _settled;
	private bool _closing;

	/// <summary>播放一次完整的 3D/2D 骰子抛掷动画，结算落地后返回（或被玩家点击快进）。</summary>
	internal static Task PlayAsync(StealDiceVisualRequest request)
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
			_style = cfg.DiceStyle,
			_fastMode = cfg.FastDiceAnimation,
			_holdDuration = cfg.FastDiceAnimation ? HoldDurationFast : HoldDurationNormal,
			_classicRollDuration = cfg.FastDiceAnimation ? 0.62f : 1.15f,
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

		BuildStage(gameFont);
		InitializeDiceBodies();
		PlayEntranceAnimation();
	}

	public override void _GuiInput(InputEvent @event)
	{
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

		float dt = Mathf.Min(0.05f, (float)delta);
		_elapsed += dt;

		if (_style == ShopHeistConfig.DiceStyleClassic2D)
		{
			StepClassic2D(dt);
		}
		else
		{
			Step3DPhysics(dt);
		}
	}

	private void BuildStage(Font? gameFont)
	{
		bool compact = _request.CompactCoopMode;
		Vector2 stageSize = compact ? new Vector2(460f, 290f) : new Vector2(560f, 385f);

		_dieCanvas = new SpireDieCanvas
		{
			CustomMinimumSize = stageSize,
			Size = stageSize,
			MouseFilter = MouseFilterEnum.Ignore
		};

		string header = $"{_request.ItemName}  ·  {_request.ActorName}  (D100 ≤ {_request.TargetChance})";
		_dieCanvas.Configure(gameFont, compact, _style, header, _request.TargetChance);
		_stageHost = _dieCanvas;

		var center = new CenterContainer
		{
			MouseFilter = MouseFilterEnum.Ignore
		};
		center.SetAnchorsAndOffsetsPreset(compact ? LayoutPreset.TopWide : LayoutPreset.FullRect);
		if (compact)
		{
			center.OffsetTop = 24f;
		}
		center.AddChild(_dieCanvas);
		AddChild(center);
	}

	private void InitializeDiceBodies()
	{
		_dice.Clear();
		float speedScale = _fastMode ? 0.56f : 1.0f;

		if (_style == ShopHeistConfig.DiceStyle3DD10Pair)
		{
			int tensIdx = (_request.FinalRoll % 100) / 10;
			int onesIdx = _request.FinalRoll % 10;
			bool decisiveDecade = (_request.TargetChance / 10) == tensIdx;

			_dice.Add(new DieRenderBody
			{
				Mesh = D10TensMesh,
				EndXRatio = 0.34f,
				StartXOffset = -165f,
				TargetFaceIndex = tensIdx,
				TargetRotation = D10TensMesh.Faces[tensIdx].AlignToCamera,
				Rotation = D10TensMesh.Faces[tensIdx].AlignToCamera,
				SpinAxis = new Vec3(0.78f, 0.95f, 0.36f).Normalized(),
				TotalSpins = 2.6f,
				Duration = 0.88f * speedScale,
				Landed = false
			});

			_dice.Add(new DieRenderBody
			{
				Mesh = D10OnesMesh,
				EndXRatio = 0.66f,
				StartXOffset = 165f,
				TargetFaceIndex = onesIdx,
				TargetRotation = D10OnesMesh.Faces[onesIdx].AlignToCamera,
				Rotation = D10OnesMesh.Faces[onesIdx].AlignToCamera,
				SpinAxis = new Vec3(-0.76f, 0.98f, -0.40f).Normalized(),
				TotalSpins = decisiveDecade ? 3.5f : 2.9f,
				Duration = (decisiveDecade ? 1.66f : 1.32f) * speedScale,
				Landed = false
			});
		}
		else if (_style == ShopHeistConfig.DiceStyle3DD20)
		{
			_dice.Add(new DieRenderBody
			{
				Mesh = D20Mesh,
				EndXRatio = 0.5f,
				StartXOffset = -165f,
				TargetFaceIndex = 0,
				ResultFaceOverrideLabel = _request.FinalRoll.ToString(),
				TargetRotation = D20Mesh.Faces[0].AlignToCamera,
				Rotation = D20Mesh.Faces[0].AlignToCamera,
				SpinAxis = new Vec3(0.82f, 0.94f, 0.38f).Normalized(),
				TotalSpins = _nearMissSuspense ? 3.4f : 2.7f,
				Duration = (_nearMissSuspense ? 1.50f : 1.24f) * speedScale,
				Landed = false
			});
		}

		_dieCanvas?.SetDiceBodies(_dice);
	}

	private void Step3DPhysics(float dt)
	{
		if (!_settled)
		{
			bool allLanded = true;
			foreach (DieRenderBody die in _dice)
			{
				if (die.Landed)
				{
					if (die.RingWave < 1f)
					{
						die.RingWave += dt;
					}
					continue;
				}

				float t = Mathf.Clamp(_elapsed / die.Duration, 0f, 1f);

				// 侧向抛掷摩擦减速滑入中心
				float easeX = 1f - MathF.Pow(1f - t, 2.8f);
				die.XOffset = die.StartXOffset * (1f - easeX);

				// 三段衰减地毯弹跳抛物线
				float bPhase = t * 3.0f;
				int bIdx = (int)MathF.Floor(bPhase);
				float bLocal = bPhase - bIdx;
				float bHeight = MathF.Pow(0.42f, bIdx);
				float arc = MathF.Sin(bLocal * Mathf.Pi);
				die.YOffset = -arc * (_request.CompactCoopMode ? 32f : 44f) * bHeight;
				die.ZLift = arc * bHeight;

				// 物理四元数减速自转，最终精准贴合正面镜头
				float easeRot = 1f - MathF.Pow(1f - t, 3.4f);
				float remAngle = (1f - easeRot) * die.TotalSpins * Mathf.Tau;
				die.Rotation = Quat.FromAxisAngle(die.SpinAxis, remAngle) * die.TargetRotation;

				if (bIdx > die.BounceCount && bIdx <= 2)
				{
					die.BounceCount = bIdx;
					if (!_request.CompactCoopMode)
					{
						NativeFeedbackHelper.PlayDieBounce(MathF.Pow(0.65f, bIdx));
					}
					_dieCanvas?.SpawnDustPuff(die.EndXRatio, die.XOffset);
				}

				if (t >= 1f)
				{
					die.Landed = true;
					die.XOffset = 0f;
					die.YOffset = 0f;
					die.ZLift = 0f;
					die.Rotation = die.TargetRotation;
					die.RingWave = 0f;
					if (!_request.CompactCoopMode)
					{
						NativeFeedbackHelper.PlayDieBounce(0.95f);
					}
					_dieCanvas?.SpawnDustPuff(die.EndXRatio, 0f);
				}
				else
				{
					allLanded = false;
				}
			}

			// 命运刻度盘指针动态追踪（双百分骰十位先停后锁定到该十位区间！）
			float targetNeedle = 50f + MathF.Sin(_elapsed * 11.5f) * 44f;
			if (_style == ShopHeistConfig.DiceStyle3DD10Pair && _dice.Count == 2 && _dice[0].Landed)
			{
				int tensBase = _dice[0].TargetFaceIndex * 10;
				targetNeedle = Mathf.Clamp(tensBase + 4.5f + MathF.Sin(_elapsed * 18f) * 4.5f, 1f, 100f);
			}
			_needleValue += (targetNeedle - _needleValue) * Mathf.Min(1f, dt * 14f);

			string rollingTitle = _style == ShopHeistConfig.DiceStyle3DD10Pair && _dice.Count == 2 && _dice[0].Landed
				? ShopHeistText.DiceTensLockedRolling(_dice[0].Mesh.Faces[_dice[0].TargetFaceIndex].DefaultLabel)
				: ShopHeistText.DiceRollingTitle();

			_dieCanvas?.UpdateFrame(
				dt,
				_needleValue,
				settled: false,
				_request.Verdict,
				rollingTitle,
				ShopHeistText.DiceRollingSubline(_request.TargetChance),
				_request.FinalRoll,
				0f,
				0f,
				_glintSweep);

			if (allLanded)
			{
				LockVerdict();
			}
		}
		else
		{
			StepPostSettle(dt);
		}
	}

	private void StepClassic2D(float dt)
	{
		float totalRollTime = _classicRollDuration + (_nearMissSuspense ? 0.22f : 0f);
		if (!_settled)
		{
			float t = Mathf.Clamp(_elapsed / totalRollTime, 0f, 1f);
			float eased = 1f - MathF.Pow(1f - t, 3.2f);
			int totalTicks = _request.CompactCoopMode ? 12 : 18;
			int bucket = Math.Clamp((int)(eased * totalTicks), 0, totalTicks);

			if (bucket != _classicLastBucket && bucket < totalTicks)
			{
				_classicLastBucket = bucket;
				if (_nearMissSuspense && bucket >= totalTicks - 2)
				{
					int offset = bucket == totalTicks - 2 ? (_request.FinalRoll <= _request.TargetChance ? 2 : -2) : 0;
					_classicDisplayedNumber = Math.Clamp(_request.TargetChance + offset, 1, 100);
				}
				else
				{
					_classicDisplayedNumber = ComputeVisualTickNumber(bucket, _request.FinalRoll);
				}

				if (!_request.CompactCoopMode)
				{
					NativeFeedbackHelper.PlayDiceTick();
				}
			}

			_needleValue += (_classicDisplayedNumber - _needleValue) * Mathf.Min(1f, dt * 16f);
			float wobble = MathF.Sin(_elapsed * 26f) * (1f - eased) * 0.28f;
			float bounce = MathF.Abs(MathF.Sin(_elapsed * 16f)) * (1f - eased) * -14f;

			_dieCanvas?.UpdateFrame(
				dt,
				_needleValue,
				settled: false,
				_request.Verdict,
				ShopHeistText.DiceRollingTitle(),
				ShopHeistText.DiceRollingSubline(_request.TargetChance),
				_classicDisplayedNumber,
				wobble,
				bounce,
				_glintSweep);

			if (_elapsed >= totalRollTime)
			{
				LockVerdict();
			}
		}
		else
		{
			StepPostSettle(dt);
		}
	}

	private void StepPostSettle(float dt)
	{
		_postSettleElapsed += dt;
		if (_glintSweep < 1.6f)
		{
			_glintSweep += dt * 1.45f;
		}

		foreach (DieRenderBody die in _dice)
		{
			if (die.RingWave < 1f)
			{
				die.RingWave += dt;
			}
		}

		// 弹簧物理回正刻度指针至最终点数
		float force = (_request.FinalRoll - _needleValue) * 75f;
		_needleVel = (_needleVel + force * dt) * MathF.Pow(0.06f, dt);
		_needleValue += _needleVel * dt;

		_dieCanvas?.UpdateFrame(
			dt,
			_needleValue,
			settled: true,
			_request.Verdict,
			_request.VerdictHeadline,
			_request.VerdictSubline,
			_request.FinalRoll,
			0f,
			0f,
			_glintSweep);

		if (_postSettleElapsed >= _holdDuration)
		{
			BeginClose();
		}
	}

	private void PlayEntranceAnimation()
	{
		if (_backdrop != null)
		{
			Tween bgTween = CreateTween();
			bgTween.TweenProperty(_backdrop, "color:a", 0.56f, 0.22);
		}

		if (_stageHost != null)
		{
			_stageHost.Modulate = StsColors.transparentWhite;
			_stageHost.Scale = new Vector2(0.86f, 0.86f);
			Callable.From(() =>
			{
				if (_stageHost == null || !GodotObject.IsInstanceValid(_stageHost))
				{
					return;
				}

				_stageHost.PivotOffset = _stageHost.Size * 0.5f;
				Tween tween = CreateTween().SetParallel();
				tween.TweenProperty(_stageHost, "modulate:a", 1f, 0.20);
				tween.TweenProperty(_stageHost, "scale", Vector2.One, 0.28)
					.SetEase(Tween.EaseType.Out)
					.SetTrans(Tween.TransitionType.Back);
			}).CallDeferred();
		}
	}

	private void LockVerdict()
	{
		_settled = true;
		_postSettleElapsed = 0f;
		_glintSweep = -0.35f;
		_classicDisplayedNumber = _request.FinalRoll;

		_dieCanvas?.SpawnVerdictParticles(_request.Verdict);

		if (_stageHost != null && GodotObject.IsInstanceValid(_stageHost))
		{
			_stageHost.PivotOffset = _stageHost.Size * 0.5f;
			Tween punch = CreateTween();
			punch.TweenProperty(_stageHost, "scale", new Vector2(1.045f, 1.045f), 0.08)
				.SetEase(Tween.EaseType.Out);
			punch.TweenProperty(_stageHost, "scale", Vector2.One, 0.20)
				.SetEase(Tween.EaseType.Out)
				.SetTrans(Tween.TransitionType.Elastic);
		}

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

		if (_stageHost != null)
		{
			tween.TweenProperty(_stageHost, "modulate:a", 0f, 0.18);
			tween.TweenProperty(_stageHost, "scale", new Vector2(0.92f, 0.92f), 0.18);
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
		uint x = (uint)((bucket + 1) * 73856093 ^ (salt * 19349663));
		x ^= x << 13;
		x ^= x >> 17;
		x ^= x << 5;
		return (int)(x % 100U) + 1;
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

using Godot;
using MegaCrit.Sts2.Core.Helpers;
using ShopHeist.Config;
using static ShopHeist.UI.SpireMath3D;

namespace ShopHeist.UI;

/// <summary>单颗 3D 骰子的实时渲染状态快照（支持单颗 D20 或双颗 D10×2）。</summary>
internal sealed class DieRenderBody
{
	public PolyMesh3D Mesh { get; init; } = D20Mesh;
	public float EndXRatio { get; set; } = 0.5f;
	public float StartXOffset { get; set; }
	public float XOffset { get; set; }
	public float YOffset { get; set; }
	public float ZLift { get; set; }
	public Quat Rotation { get; set; } = Quat.Identity;
	public Quat TargetRotation { get; set; } = Quat.Identity;
	public Vec3 SpinAxis { get; set; } = new(0.8f, 1f, 0.4f);
	public float TotalSpins { get; set; } = 3f;
	public int TargetFaceIndex { get; set; }
	public string? ResultFaceOverrideLabel { get; set; }
	public float Duration { get; set; } = 1.25f;
	public bool Landed { get; set; }
	public int BounceCount { get; set; }
	public float RingWave { get; set; } = 2f;
}

internal enum DieParticleKind
{
	Dust = 0,
	Ember = 1,
	Coin = 2
}

internal sealed class DieParticle
{
	public DieParticleKind Kind;
	public Vector2 Position;
	public Vector2 Velocity;
	public float Radius;
	public float Spin;
	public float Life;
	public float MaxLife;
	public Color Color;
}

/// <summary>
/// 顶级 Godot 4.5 2D 矢量/3D 投影画布（暗黑奇幻黄铜圣物美学，无需 .pck）：
/// - 支持 3 种风格：3D 圣物二十面骰（D20）、3D 双百分骰（D10×2）、2D 黄铜圣物骰；
/// - 商人丝绒织纹背景 + 烛火光晕 + 漂浮金尘 + 双线雕花黄铜边框与四角饰纹；
/// - 旋转双环黄铜符文法阵 + 双层倒角金属 3D 骰面（顶点渐变着色 + 双光源高光 + 透视铭文 + 落地光泽扫过）；
/// - 弧形雕花黄铜「命运刻度盘」（翡翠区 vs 暗红宝石区 + 10% 刻度 + 弹簧物理菱形指针）+ 尖塔渐收结算绶带；
/// - 落地尘雾、金翠星火、失手飞溅旋转金币等全套物理粒子。
/// </summary>
public partial class SpireDieCanvas : Control
{
	private readonly record struct VisualPalette(
		Color MetalHi,
		Color MetalMid,
		Color MetalLo,
		Color FaceDark,
		Color FaceMid,
		Color Glow,
		Color Accent,
		Color RibbonBg);

	private static readonly VisualPalette NeutralPal = new(
		new Color("FFF3C4"), new Color("D8A94E"), new Color("7D541B"),
		new Color("191D29"), new Color("2C3344"),
		new Color(0.89f, 0.71f, 0.35f, 0.34f), new Color("E8BE67"), new Color("1D1824"));

	private static readonly VisualPalette SuccessPal = new(
		new Color("FFF4C8"), new Color("DFB658"), new Color("7D581D"),
		new Color("122E27"), new Color("225644"),
		new Color(0.24f, 0.81f, 0.61f, 0.42f), new Color("5BE6B2"), new Color("112520"));

	private static readonly VisualPalette FinedPal = new(
		new Color("FFE2B3"), new Color("D98C36"), new Color("733D12"),
		new Color("341F12"), new Color("58341C"),
		new Color(0.91f, 0.57f, 0.22f, 0.42f), new Color("F2AE52"), new Color("261810"));

	private static readonly VisualPalette CombatPal = new(
		new Color("FFD0C7"), new Color("C9444F"), new Color("5D151D"),
		new Color("380F16"), new Color("601924"),
		new Color(0.86f, 0.24f, 0.30f, 0.48f), new Color("F06572"), new Color("2A1015"));

	private static readonly Vec3 KeyLight = new Vec3(-0.48f, -0.60f, 0.64f).Normalized();
	private static readonly Vec3 RimLight = new Vec3(0.65f, 0.45f, 0.35f).Normalized();
	private static readonly Vec3 KeyHalf = (KeyLight + new Vec3(0f, 0f, 1f)).Normalized();

	private Font? _font;
	private bool _compact;
	private string _style = ShopHeistConfig.DiceStyle3DD20;

	private string _headerText = string.Empty;
	private string _ribbonTitle = string.Empty;
	private string _ribbonSub = string.Empty;

	private int _targetChance = 50;
	private int _classicDisplayedNumber = 50;
	private float _classicTilt;
	private float _classicOffsetY;

	private bool _settled;
	private DiceVerdictKind _verdict;
	private float _time;
	private float _settleTime;
	private float _sigilAngle;
	private float _needleValue = 50f;
	private float _glintSweep = -0.6f;

	private List<DieRenderBody> _dice = new();
	private readonly List<DieParticle> _particles = new();
	private readonly Vector3[] _ambientMotes = new Vector3[22];

	internal void Configure(Font? font, bool compact, string style, string headerText, int targetChance)
	{
		_font = font;
		_compact = compact;
		_style = style;
		_headerText = headerText;
		_targetChance = Math.Clamp(targetChance, 1, 99);
		_needleValue = targetChance;

		// 确定性种子初始化漂浮烛火金尘
		for (int i = 0; i < _ambientMotes.Length; i++)
		{
			float fx = ((i * 73 + 19) % 100) / 100f;
			float fy = ((i * 41 + 37) % 100) / 100f;
			float phase = i * 0.63f;
			_ambientMotes[i] = new Vector3(fx, fy, phase);
		}
	}

	internal void SetDiceBodies(List<DieRenderBody> dice)
	{
		_dice = dice;
	}

	internal void UpdateFrame(
		float dt,
		float needleValue,
		bool settled,
		DiceVerdictKind verdict,
		string ribbonTitle,
		string ribbonSub,
		int classicNumber,
		float classicTilt,
		float classicOffsetY,
		float glintSweep)
	{
		_time += dt;
		_sigilAngle += dt * 0.30f;
		_needleValue = needleValue;
		_settled = settled;
		_verdict = verdict;
		_ribbonTitle = ribbonTitle;
		_ribbonSub = ribbonSub;
		_classicDisplayedNumber = classicNumber;
		_classicTilt = classicTilt;
		_classicOffsetY = classicOffsetY;
		_glintSweep = glintSweep;
		if (settled)
		{
			_settleTime += dt;
		}

		for (int i = 0; i < _ambientMotes.Length; i++)
		{
			Vector3 m = _ambientMotes[i];
			float nx = (m.X + Mathf.Sin(m.Z) * 0.012f * dt + 1f) % 1f;
			float ny = (m.Y - (0.014f + (i % 4) * 0.004f) * dt + 1f) % 1f;
			_ambientMotes[i] = new Vector3(nx, ny, m.Z);
		}

		for (int i = _particles.Count - 1; i >= 0; i--)
		{
			DieParticle p = _particles[i];
			p.Life += dt;
			if (p.Life >= p.MaxLife)
			{
				_particles.RemoveAt(i);
				continue;
			}

			p.Position += p.Velocity * dt;
			if (p.Kind == DieParticleKind.Coin)
			{
				p.Velocity = new Vector2(p.Velocity.X, p.Velocity.Y + 340f * dt);
			}
			else
			{
				p.Velocity *= 0.94f;
			}
		}

		QueueRedraw();
	}

	internal void SpawnDustPuff(float xRatio, float xOffset)
	{
		Vector2 sz = Size;
		if (sz.X <= 10f)
		{
			return;
		}

		float dieY = _compact ? sz.Y * 0.43f : sz.Y * 0.40f;
		float dieR = _compact ? 40f : 56f;
		var origin = new Vector2(sz.X * xRatio + xOffset, dieY + dieR * 0.95f);

		for (int i = 0; i < 8; i++)
		{
			float a = i * (Mathf.Tau / 8f) + (i % 2) * 0.25f;
			float spd = 30f + (i % 3) * 20f;
			_particles.Add(new DieParticle
			{
				Kind = DieParticleKind.Dust,
				Position = origin,
				Velocity = new Vector2(Mathf.Cos(a) * spd, Mathf.Sin(a) * spd * 0.35f - 10f),
				Radius = 3.5f + (i % 3) * 1.5f,
				MaxLife = 0.50f,
				Color = new Color(0.88f, 0.74f, 0.47f, 0.42f)
			});
		}
	}

	internal void SpawnVerdictParticles(DiceVerdictKind verdict)
	{
		Vector2 sz = Size;
		if (sz.X <= 10f)
		{
			return;
		}

		float dieY = _compact ? sz.Y * 0.43f : sz.Y * 0.40f;
		float[] centers = _dice.Count > 1
			? new[] { sz.X * _dice[0].EndXRatio, sz.X * _dice[1].EndXRatio }
			: new[] { sz.X * 0.5f };

		foreach (float cx in centers)
		{
			var origin = new Vector2(cx, dieY);
			if (verdict == DiceVerdictKind.Fined)
			{
				// 失手罚款：旋转飞溅的金属金币！
				for (int i = 0; i < 10; i++)
				{
					float a = -Mathf.Pi * 0.85f + (i / 9f) * Mathf.Pi * 0.70f;
					float spd = 85f + (i % 4) * 26f;
					_particles.Add(new DieParticle
					{
						Kind = DieParticleKind.Coin,
						Position = origin,
						Velocity = new Vector2(Mathf.Cos(a) * spd, Mathf.Sin(a) * spd - 40f),
						Radius = 5.5f,
						Spin = i * 0.7f,
						MaxLife = 0.95f,
						Color = new Color("F5CA63")
					});
				}
			}
			else
			{
				int count = verdict == DiceVerdictKind.CombatTriggered ? 22 : 18;
				Color cA = verdict == DiceVerdictKind.Success ? new Color("F7D77F") : new Color("FFB070");
				Color cB = verdict == DiceVerdictKind.Success ? new Color("5BE6B2") : new Color("E84A58");
				for (int i = 0; i < count; i++)
				{
					float a = i * (Mathf.Tau / count) + 0.17f;
					float spd = 55f + (i % 5) * 22f;
					_particles.Add(new DieParticle
					{
						Kind = DieParticleKind.Ember,
						Position = origin,
						Velocity = new Vector2(Mathf.Cos(a) * spd, Mathf.Sin(a) * spd - 16f),
						Radius = 2.4f + (i % 3) * 1.1f,
						MaxLife = 0.85f,
						Color = i % 2 == 0 ? cA : cB
					});
				}
			}
		}
	}

	public override void _Draw()
	{
		Vector2 sz = Size;
		if (sz.X <= 20f || sz.Y <= 20f)
		{
			return;
		}

		VisualPalette pal = !_settled
			? NeutralPal
			: _verdict switch
			{
				DiceVerdictKind.Success => SuccessPal,
				DiceVerdictKind.Fined => FinedPal,
				_ => CombatPal
			};

		// 1) 商人丝绒地毯底色 + 菱形暗纹 + 摇曳烛火光晕 + 漂浮金尘
		DrawMerchantVelvetBackdrop(sz, pal);

		// 2) 雕花双线古铜金框与四角铆钉饰纹
		DrawOrnateFrame(sz, pal);

		// 3) 顶部铭文标题
		Font? drawFont = _font ?? ThemeDB.FallbackFont;
		if (drawFont != null)
		{
			int headerSize = _compact ? 17 : 21;
			DrawCenteredText(drawFont, new Vector2(sz.X * 0.5f, _compact ? 28f : 34f), _headerText, headerSize, new Color("EED08B"), 5);
		}

		// 4) 旋转黄铜符文法阵 + 核心骰子（3D D20 / 3D D10×2 / 2D 经典）
		float dieY = _compact ? sz.Y * 0.43f : sz.Y * 0.40f;
		float dieR = _compact
			? (_style == ShopHeistConfig.DiceStyle3DD10Pair ? 34f : 42f)
			: (_style == ShopHeistConfig.DiceStyle3DD10Pair ? 52f : 62f);

		float sigilAlpha = _settled ? Mathf.Min(1f, _settleTime * 2.5f) * 0.80f : 0.24f;
		if (_style == ShopHeistConfig.DiceStyleClassic2D)
		{
			DrawArcaneSigil(new Vector2(sz.X * 0.5f, dieY), dieR, _sigilAngle, pal, sigilAlpha);
			DrawClassic2DDie(new Vector2(sz.X * 0.5f, dieY + _classicOffsetY), dieR, pal, drawFont);
		}
		else
		{
			foreach (DieRenderBody die in _dice)
			{
				bool showVerdict = _settled || (_style == ShopHeistConfig.DiceStyle3DD10Pair && die.Landed);
				VisualPalette diePal = _settled ? pal : NeutralPal;
				float dAlpha = die.Landed ? (_settled ? 0.78f : 0.46f) : 0.16f;
				float floatY = _settled ? Mathf.Sin(_time * 2.4f) * 2.5f : 0f;
				var baseCenter = new Vector2(sz.X * die.EndXRatio, dieY + floatY);

				DrawArcaneSigil(baseCenter, dieR * 0.96f, _sigilAngle, diePal, dAlpha);
				DrawChamferedDie3D(die, baseCenter, dieR, diePal, showVerdict, drawFont);
			}
		}

		// 5) 尘雾 / 星火 / 旋转金币粒子
		DrawParticles();

		// 6) 弧形雕花黄铜命运刻度盘
		float arcTopY = _compact ? sz.Y - 76f : sz.Y - 102f;
		DrawFateArcGauge(sz.X, arcTopY, _targetChance, _needleValue, pal, _settled, drawFont);

		// 7) 尖塔渐收结算绶带
		float ribbonY = _compact ? sz.Y - 52f : sz.Y - 64f;
		float ribbonReveal = _settled ? Mathf.Min(1f, _settleTime * 4.5f) : 0.92f;
		DrawBannerRibbon(sz.X, ribbonY, pal, _ribbonTitle, _ribbonSub, ribbonReveal, drawFont);
	}

	private void DrawMerchantVelvetBackdrop(Vector2 sz, VisualPalette pal)
	{
		DrawRect(new Rect2(Vector2.Zero, sz), new Color("150F1B"));

		// 丝绒菱形织纹网格（轻量线条，营造地毯质感）
		Color weaveColor = new(0.86f, 0.70f, 0.38f, 0.045f);
		const float step = 42f;
		for (float x = -sz.Y; x < sz.X + sz.Y; x += step)
		{
			DrawLine(new Vector2(x, 0f), new Vector2(x + sz.Y, sz.Y), weaveColor, 1f);
			DrawLine(new Vector2(x + sz.Y, 0f), new Vector2(x, sz.Y), weaveColor, 1f);
		}

		// 暖烛光中心晕染（战斗翻脸时切为暗红血雾）
		float flicker = 0.94f + Mathf.Sin(_time * 5.2f) * 0.04f + Mathf.Sin(_time * 13.1f) * 0.02f;
		Color bloom = _settled && _verdict == DiceVerdictKind.CombatTriggered
			? new Color(0.75f, 0.15f, 0.20f, 0.14f * flicker)
			: new Color(0.86f, 0.65f, 0.32f, 0.11f * flicker);
		var bloomCenter = new Vector2(sz.X * 0.5f, sz.Y * 0.38f);
		for (int i = 3; i >= 1; i--)
		{
			DrawCircle(bloomCenter, sz.X * (0.16f * i), new Color(bloom.R, bloom.G, bloom.B, bloom.A / i));
		}

		// 漂浮烛火金尘
		for (int i = 0; i < _ambientMotes.Length; i++)
		{
			Vector3 m = _ambientMotes[i];
			float a = 0.13f + 0.15f * Mathf.Sin(_time * 1.8f + m.Z);
			DrawCircle(new Vector2(m.X * sz.X, m.Y * sz.Y), 1.4f + (i % 2) * 0.8f, new Color(0.96f, 0.84f, 0.54f, a));
		}
	}

	private void DrawOrnateFrame(Vector2 sz, VisualPalette pal)
	{
		DrawRect(new Rect2(5f, 5f, sz.X - 10f, sz.Y - 10f), pal.MetalMid, filled: false, width: 2f);
		DrawRect(new Rect2(10f, 10f, sz.X - 20f, sz.Y - 20f), new Color(pal.MetalHi.R, pal.MetalHi.G, pal.MetalHi.B, 0.22f), filled: false, width: 1f);

		const float cLen = 18f;
		(Vector2 Pos, Vector2 Sign)[] corners =
		{
			(new Vector2(5f, 5f), new Vector2(1f, 1f)),
			(new Vector2(sz.X - 5f, 5f), new Vector2(-1f, 1f)),
			(new Vector2(5f, sz.Y - 5f), new Vector2(1f, -1f)),
			(new Vector2(sz.X - 5f, sz.Y - 5f), new Vector2(-1f, -1f))
		};

		foreach ((Vector2 p, Vector2 s) in corners)
		{
			DrawLine(new Vector2(p.X, p.Y + s.Y * cLen), p, pal.MetalHi, 2.5f);
			DrawLine(p, new Vector2(p.X + s.X * cLen, p.Y), pal.MetalHi, 2.5f);
			DrawCircle(new Vector2(p.X + s.X * 9f, p.Y + s.Y * 9f), 2.5f, pal.MetalMid);
		}
	}

	private void DrawArcaneSigil(Vector2 center, float radius, float angle, VisualPalette pal, float alpha)
	{
		if (alpha <= 0.01f)
		{
			return;
		}

		// 柔和法阵辉光
		DrawCircle(center, radius * 1.32f, new Color(pal.Glow.R, pal.Glow.G, pal.Glow.B, pal.Glow.A * alpha * 0.45f));
		DrawCircle(center, radius * 0.92f, new Color(pal.Glow.R, pal.Glow.G, pal.Glow.B, pal.Glow.A * alpha * 0.65f));

		// 外圈实线黄铜符文环
		Color ringCol = new(pal.MetalMid.R, pal.MetalMid.G, pal.MetalMid.B, alpha);
		DrawArc(center, radius * 1.12f, 0f, Mathf.Tau, 48, ringCol, 1.4f, antialiased: true);

		// 虚线外环（16 段短弧）
		Color dashCol = new(pal.Accent.R, pal.Accent.G, pal.Accent.B, alpha * 0.85f);
		for (int i = 0; i < 16; i++)
		{
			float a0 = angle + i * (Mathf.Tau / 16f);
			DrawArc(center, radius * 1.24f, a0, a0 + 0.18f, 6, dashCol, 1.3f, antialiased: true);
		}

		// 八方位黄铜符文钉
		for (int i = 0; i < 8; i++)
		{
			float a = angle + i * (Mathf.Tau / 8f);
			Vector2 pt = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (radius * 1.12f);
			Color dotCol = i % 2 == 0
				? new Color(pal.MetalHi.R, pal.MetalHi.G, pal.MetalHi.B, alpha)
				: new Color(pal.Accent.R, pal.Accent.G, pal.Accent.B, alpha);
			DrawCircle(pt, i % 2 == 0 ? 2.6f : 1.7f, dotCol);
		}

		// 反向旋转的内八角法阵线
		var oct = new Vector2[9];
		for (int i = 0; i < 8; i++)
		{
			float a = -angle * 1.3f + i * (Mathf.Tau / 8f);
			oct[i] = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (radius * 0.96f);
		}
		oct[8] = oct[0];
		DrawPolyline(oct, new Color(1f, 0.91f, 0.68f, alpha * 0.25f), 1.1f, antialiased: true);
	}

	private void DrawChamferedDie3D(
		DieRenderBody die,
		Vector2 baseCenter,
		float radius,
		VisualPalette pal,
		bool showVerdictHighlight,
		Font? drawFont)
	{
		const float fov = 3.4f;
		var center = new Vector2(baseCenter.X + die.XOffset, baseCenter.Y + die.YOffset);
		float rScaled = radius * (1f + die.ZLift * 0.16f);

		// 随腾空高度收缩淡化的柔和地毯投影
		float shadowScale = Mathf.Clamp(1f - die.ZLift * 0.42f, 0.45f, 1.05f);
		float shadowAlpha = Mathf.Clamp(0.42f - die.ZLift * 0.24f, 0.12f, 0.45f);
		DrawEllipse(new Vector2(center.X, baseCenter.Y + radius * 1.08f), radius * 0.82f * shadowScale, radius * 0.20f * shadowScale, new Color(0f, 0f, 0f, shadowAlpha));

		// 落地冲击波光环
		if (die.Landed && die.RingWave < 0.85f)
		{
			float w = die.RingWave / 0.85f;
			Color rc = new(pal.Accent.R, pal.Accent.G, pal.Accent.B, (1f - w) * 0.68f);
			DrawArc(center, radius * (0.95f + w * 0.88f), 0f, Mathf.Tau, 40, rc, 2.6f * (1f - w * 0.45f), antialiased: true);
		}

		Vec3[] verts = die.Mesh.Vertices;
		var projVerts = new Vector2[verts.Length];
		for (int i = 0; i < verts.Length; i++)
		{
			Vec3 rv = die.Rotation.Rotate(verts[i]);
			projVerts[i] = ProjectPoint(rv, center, rScaled, fov);
		}

		var visible = new List<(PolyFace3D Face, int Index, Vec3 Normal, Vec3 Center)>(die.Mesh.Faces.Length);
		for (int i = 0; i < die.Mesh.Faces.Length; i++)
		{
			PolyFace3D f = die.Mesh.Faces[i];
			Vec3 rn = die.Rotation.Rotate(f.Normal);
			Vec3 rc = die.Rotation.Rotate(f.Center);
			Vec3 viewV = new Vec3(-rc.X, -rc.Y, fov - rc.Z).Normalized();
			if (Vec3.Dot(rn, viewV) <= -0.02f)
			{
				continue;
			}

			visible.Add((f, i, rn, rc));
		}

		visible.Sort(static (a, b) => a.Center.Z.CompareTo(b.Center.Z));

		foreach ((PolyFace3D face, int idx, Vec3 rn, Vec3 rc) in visible)
		{
			int count = face.VertexIndices.Length;
			var outer2D = new Vector2[count];
			var inset2D = new Vector2[count];
			for (int k = 0; k < count; k++)
			{
				outer2D[k] = projVerts[face.VertexIndices[k]];
				inset2D[k] = ProjectPoint(die.Rotation.Rotate(face.InsetVertices[k]), center, rScaled, fov);
			}

			float keyDiff = MathF.Max(0f, Vec3.Dot(rn, KeyLight));
			float rimDiff = MathF.Max(0f, Vec3.Dot(rn, RimLight));
			float spec = MathF.Pow(MathF.Max(0f, Vec3.Dot(rn, KeyHalf)), 28f);
			bool isResult = showVerdictHighlight && idx == die.TargetFaceIndex;

			// 1) 外层古铜金属斜边（顶点色渐层模拟真实金属倒角受光）
			float rimLum = 0.54f + keyDiff * 0.62f + spec * 0.42f + face.PatinaOffset;
			Color bevelTop = isResult
				? pal.MetalHi
				: new Color(Mathf.Min(1f, 0.85f * rimLum), Mathf.Min(1f, 0.67f * rimLum), Mathf.Min(1f, 0.33f * rimLum));
			Color bevelBot = isResult
				? pal.MetalLo
				: new Color(bevelTop.R * 0.52f, bevelTop.G * 0.48f, bevelTop.B * 0.42f);

			var bevelColors = new Color[count];
			for (int k = 0; k < count; k++)
			{
				bevelColors[k] = k == 0 ? bevelTop : bevelTop.Lerp(bevelBot, (float)k / count);
			}
			DrawPolygon(outer2D, bevelColors);
			DrawPolyline(CloseLoop(outer2D), new Color(0.04f, 0.03f, 0.06f, 0.78f), 1.2f, antialiased: true);

			// 2) 内切凹槽黑曜石 / 翡翠 / 琥珀 / 绯红珐琅骰面
			Color fDark = isResult ? pal.FaceDark : NeutralPal.FaceDark;
			Color fMid = isResult ? pal.FaceMid : NeutralPal.FaceMid;
			float shade = 0.50f + keyDiff * 0.76f + face.PatinaOffset;
			float specAdd = spec * 0.32f;
			float rimBlue = rimDiff * 0.10f;

			// 落地瞬间在正面扫过一道金属高光
			float sheenBoost = isResult && _glintSweep > -0.3f && _glintSweep < 1.3f
				? MathF.Max(0f, 1f - MathF.Abs(_glintSweep - 0.5f) * 2.2f) * 0.28f
				: 0f;

			Color innerTop = new(
				Mathf.Clamp(fMid.R * shade + specAdd + sheenBoost, 0f, 1f),
				Mathf.Clamp(fMid.G * shade + specAdd + rimBlue * 0.4f + sheenBoost, 0f, 1f),
				Mathf.Clamp(fMid.B * shade + specAdd + rimBlue + sheenBoost, 0f, 1f));
			Color innerBot = new(
				Mathf.Clamp(fDark.R * shade, 0f, 1f),
				Mathf.Clamp(fDark.G * shade, 0f, 1f),
				Mathf.Clamp(fDark.B * shade, 0f, 1f));

			var innerColors = new Color[count];
			for (int k = 0; k < count; k++)
			{
				innerColors[k] = k == 0 ? innerTop : innerTop.Lerp(innerBot, (float)k / count);
			}
			DrawPolygon(inset2D, innerColors);

			Color lipCol = isResult
				? pal.Accent
				: new Color(1f, 0.88f, 0.60f, 0.18f + keyDiff * 0.35f);
			DrawPolyline(CloseLoop(inset2D), lipCol, isResult ? 1.8f : 1.0f, antialiased: true);

			// 3) 真正透视贴合在 3D 凹面上的雕花铭文数字（DrawSetTransformMatrix）
			float facing = MathF.Max(0f, rn.Z);
			if (drawFont != null && facing > 0.24f)
			{
				string label = idx == die.TargetFaceIndex && !string.IsNullOrEmpty(die.ResultFaceOverrideLabel)
					? die.ResultFaceOverrideLabel!
					: face.DefaultLabel;

				Vec3 ru = die.Rotation.Rotate(face.TangentU);
				Vec3 rv = die.Rotation.Rotate(face.TangentV);
				float s = die.Mesh.LabelScale;

				Vector2 pC = ProjectPoint(rc, center, rScaled, fov);
				Vector2 pU = ProjectPoint(rc + ru * s, center, rScaled, fov);
				Vector2 pV = ProjectPoint(rc + rv * s, center, rScaled, fov);

				Vector2 xAxis = (pU - pC) / 26f;
				Vector2 yAxis = (pC - pV) / 26f;

				float alpha = isResult ? 1f : MathF.Pow(facing, 0.85f) * 0.74f;
				const int faceFontSize = 32;
				Vector2 tSize = drawFont.GetStringSize(label, HorizontalAlignment.Center, -1, faceFontSize);
				Vector2 baseline = new(-tSize.X * 0.5f, tSize.Y * 0.30f);

				DrawSetTransformMatrix(new Transform2D(xAxis, yAxis, pC));
				DrawStringOutline(drawFont, baseline, label, HorizontalAlignment.Left, -1, faceFontSize, 6, new Color(0.02f, 0.01f, 0.04f, alpha * 0.95f));
				Color numCol = isResult
					? pal.Accent.Lerp(new Color("FFF9E2"), 0.32f)
					: new Color(0.96f, 0.89f, 0.73f, alpha);
				DrawString(drawFont, baseline, label, HorizontalAlignment.Left, -1, faceFontSize, numCol);
				DrawSetTransformMatrix(Transform2D.Identity);
			}
		}
	}

	private void DrawClassic2DDie(Vector2 center, float radius, VisualPalette pal, Font? drawFont)
	{
		Vector2[] outer = BuildRegularPolygon(center, radius, 8, _classicTilt + Mathf.Pi / 8f);
		Vector2[] inner = BuildRegularPolygon(center, radius * 0.74f, 8, _classicTilt + Mathf.Pi / 8f);

		DrawColoredPolygon(outer, pal.MetalMid);
		DrawColoredPolygon(inner, pal.FaceMid);
		for (int i = 0; i < 8; i++)
		{
			DrawLine(outer[i], inner[i], new Color(pal.MetalHi.R, pal.MetalHi.G, pal.MetalHi.B, 0.45f), 1.4f, antialiased: true);
		}
		DrawPolyline(CloseLoop(outer), pal.MetalHi, 2.8f, antialiased: true);
		DrawPolyline(CloseLoop(inner), pal.Accent, 1.6f, antialiased: true);

		if (drawFont != null)
		{
			int fSize = _compact ? 32 : 44;
			DrawCenteredText(drawFont, center + new Vector2(0f, fSize * 0.30f), _classicDisplayedNumber.ToString(), fSize, _settled ? pal.Accent : StsColors.cream, 7);
		}
	}

	private void DrawParticles()
	{
		foreach (DieParticle p in _particles)
		{
			float t = p.Life / p.MaxLife;
			float alpha = Mathf.Clamp(1f - t, 0f, 1f);
			if (p.Kind == DieParticleKind.Dust)
			{
				DrawCircle(p.Position, p.Radius * (1f + t * 1.4f), new Color(p.Color.R, p.Color.G, p.Color.B, p.Color.A * alpha));
			}
			else if (p.Kind == DieParticleKind.Ember)
			{
				DrawCircle(p.Position, p.Radius * (1f - t * 0.45f), new Color(p.Color.R, p.Color.G, p.Color.B, alpha));
			}
			else
			{
				// 旋转金币：横向余弦缩放模拟 3D 翻滚硬币
				float rx = Mathf.Max(1.4f, Mathf.Abs(Mathf.Cos(p.Spin + p.Life * 14f)) * p.Radius);
				DrawEllipse(p.Position, rx, p.Radius, new Color(0.96f, 0.79f, 0.39f, alpha));
			}
		}
	}

	private void DrawFateArcGauge(float width, float yTop, int chance, float currentVal, VisualPalette pal, bool settled, Font? drawFont)
	{
		float cx = width * 0.5f;
		float arcR = Mathf.Min(width * 0.45f, _compact ? 145f : 182f);
		float cy = yTop + arcR;
		float startA = -Mathf.Pi * 0.72f;
		float endA = -Mathf.Pi * 0.28f;
		float span = endA - startA;
		float splitA = startA + span * (chance / 100f);

		var arcCenter = new Vector2(cx, cy);

		// 暗凹槽底轨
		DrawArc(arcCenter, arcR, startA, endA, 48, new Color(0.03f, 0.02f, 0.05f, 0.88f), 11f, antialiased: true);
		// 翡翠玉成功区
		DrawArc(arcCenter, arcR, startA, splitA, 32, new Color("35B98A"), 6.5f, antialiased: true);
		// 暗红宝石失手区
		DrawArc(arcCenter, arcR, splitA, endA, 32, new Color("A32B3C"), 6.5f, antialiased: true);
		// 古铜双轨道边线
		Color railCol = new(0.89f, 0.71f, 0.35f, 0.55f);
		DrawArc(arcCenter, arcR + 4.5f, startA, endA, 48, railCol, 1.2f, antialiased: true);
		DrawArc(arcCenter, arcR - 4.5f, startA, endA, 48, railCol, 1.2f, antialiased: true);

		// 10% 黄铜刻度线
		for (int pct = 0; pct <= 100; pct += 10)
		{
			float a = startA + span * (pct / 100f);
			float r0 = arcR - 4.5f;
			float r1 = arcR + (pct % 50 == 0 ? 6.5f : 3.2f);
			Vector2 p0 = arcCenter + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r0;
			Vector2 p1 = arcCenter + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r1;
			Color tickCol = pct is 0 or 100 ? pal.MetalHi : new Color(1f, 0.91f, 0.68f, 0.30f);
			DrawLine(p0, p1, tickCol, pct % 50 == 0 ? 1.6f : 1.0f, antialiased: true);
		}

		// 金色宝石阈值分隔珠
		Vector2 gemPos = arcCenter + new Vector2(Mathf.Cos(splitA), Mathf.Sin(splitA)) * arcR;
		DrawCircle(gemPos, 4.4f, new Color("FFF0B8"));
		DrawArc(gemPos, 4.4f, 0f, Mathf.Tau, 16, new Color("6E4711"), 1.5f, antialiased: true);

		// 雕花菱形命运指针
		float clampedVal = Mathf.Clamp(currentVal, 1f, 100f);
		float needleA = startA + span * ((clampedVal - 0.5f) / 100f);
		Vector2 nPos = arcCenter + new Vector2(Mathf.Cos(needleA), Mathf.Sin(needleA)) * (arcR - 1f);
		float rot = needleA + Mathf.Pi * 0.5f;

		Vector2[] diamond =
		{
			RotateLocal(new Vector2(0f, -11f), rot) + nPos,
			RotateLocal(new Vector2(6f, 0f), rot) + nPos,
			RotateLocal(new Vector2(0f, 6.5f), rot) + nPos,
			RotateLocal(new Vector2(-6f, 0f), rot) + nPos
		};
		DrawColoredPolygon(diamond, settled ? pal.Accent : new Color("FFF3C4"));
		DrawPolyline(CloseLoop(diamond), new Color("160F1C"), 1.5f, antialiased: true);

		if (drawFont != null)
		{
			Vector2 leftPos = arcCenter + new Vector2(Mathf.Cos(startA), Mathf.Sin(startA)) * (arcR + 14f);
			Vector2 rightPos = arcCenter + new Vector2(Mathf.Cos(endA), Mathf.Sin(endA)) * (arcR + 14f);
			DrawCenteredText(drawFont, leftPos + new Vector2(-4f, 4f), "1", 13, new Color(1f, 0.94f, 0.78f, 0.75f), 3);
			DrawCenteredText(drawFont, rightPos + new Vector2(10f, 4f), "100", 13, new Color(1f, 0.94f, 0.78f, 0.75f), 3);
		}
	}

	private void DrawBannerRibbon(float width, float y, VisualPalette pal, string title, string sub, float reveal, Font? drawFont)
	{
		if (reveal <= 0.01f)
		{
			return;
		}

		float bw = Mathf.Min(width - 36f, _compact ? 360f : 420f) * (0.72f + 0.28f * reveal);
		float bh = _compact ? 42f : 48f;
		float bx = (width - bw) * 0.5f;

		Vector2[] ribbon =
		{
			new(bx + 14f, y),
			new(bx + bw - 14f, y),
			new(bx + bw, y + bh * 0.5f),
			new(bx + bw - 14f, y + bh),
			new(bx + 14f, y + bh),
			new(bx, y + bh * 0.5f)
		};

		DrawColoredPolygon(ribbon, new Color(pal.RibbonBg.R, pal.RibbonBg.G, pal.RibbonBg.B, reveal * 0.96f));
		DrawPolyline(CloseLoop(ribbon), new Color(pal.MetalMid.R, pal.MetalMid.G, pal.MetalMid.B, reveal), 1.8f, antialiased: true);

		if (drawFont != null)
		{
			DrawCenteredText(
				drawFont,
				new Vector2(width * 0.5f, y + (_compact ? 18f : 20f)),
				title,
				_compact ? 16 : 19,
				new Color(pal.Accent.R, pal.Accent.G, pal.Accent.B, reveal),
				4);

			if (!string.IsNullOrEmpty(sub))
			{
				DrawCenteredText(
					drawFont,
					new Vector2(width * 0.5f, y + (_compact ? 35f : 40f)),
					sub,
					_compact ? 13 : 14,
					new Color(0.95f, 0.91f, 0.83f, reveal * 0.85f),
					3);
			}
		}
	}

	private void DrawCenteredText(Font font, Vector2 centerBaseline, string text, int fontSize, Color color, int outline)
	{
		if (string.IsNullOrEmpty(text))
		{
			return;
		}

		Vector2 size = font.GetStringSize(text, HorizontalAlignment.Center, -1, fontSize);
		Vector2 pos = new(centerBaseline.X - size.X * 0.5f, centerBaseline.Y);
		if (outline > 0)
		{
			DrawStringOutline(font, pos, text, HorizontalAlignment.Left, -1, fontSize, outline, new Color(0f, 0f, 0f, color.A * 0.92f));
		}
		DrawString(font, pos, text, HorizontalAlignment.Left, -1, fontSize, color);
	}

	private void DrawEllipse(Vector2 center, float rx, float ry, Color color)
	{
		const int segs = 20;
		var pts = new Vector2[segs];
		for (int i = 0; i < segs; i++)
		{
			float a = i * (Mathf.Tau / segs);
			pts[i] = center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
		}
		DrawColoredPolygon(pts, color);
	}

	private static Vector2 ProjectPoint(Vec3 p, Vector2 center, float radius, float fov)
	{
		float k = fov / (fov - p.Z);
		return new Vector2(center.X + p.X * radius * k, center.Y - p.Y * radius * k);
	}

	private static Vector2 RotateLocal(Vector2 p, float rad)
	{
		float c = Mathf.Cos(rad);
		float s = Mathf.Sin(rad);
		return new Vector2(p.X * c - p.Y * s, p.X * s + p.Y * c);
	}

	private static Vector2[] BuildRegularPolygon(Vector2 center, float radius, int sides, float rotation)
	{
		var pts = new Vector2[sides];
		for (int i = 0; i < sides; i++)
		{
			float angle = rotation + i * (Mathf.Tau / sides);
			pts[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
		}
		return pts;
	}

	private static Vector2[] CloseLoop(Vector2[] polygon)
	{
		var loop = new Vector2[polygon.Length + 1];
		Array.Copy(polygon, loop, polygon.Length);
		loop[^1] = polygon[0];
		return loop;
	}
}

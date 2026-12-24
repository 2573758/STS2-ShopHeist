using Godot;
using MegaCrit.Sts2.Core.Helpers;

namespace ShopHeist.UI;

/// <summary>
/// 纯 Godot 2D 矢量绘制的尖塔黄铜圣物 D100 多面骰（顶级 Control 节点，完全兼容 Godot 4.5 C# Source Generator）：
/// - 八角黄铜棱面骰体 + 内切高光线 + 底部动态投影；
/// - 落地冲击波光环与八向星芒粒子；
/// - 底部 1..100 成功/失败区间概率条、金色阈值刻度与动态游标指针。
/// </summary>
internal partial class SpireDieCanvas : Control
{
	private Font? _font;
	private bool _compact;

	private int _number = 50;
	private int _targetChance = 50;
	private float _tiltRadians;
	private float _offsetY;
	private bool _settled;
	private DiceVerdictKind _verdict;
	private float _pulseTime;

	public void Configure(Font? font, bool compact)
	{
		_font = font;
		_compact = compact;
	}

	public void UpdateRollState(
		int number,
		int targetChance,
		float tiltRadians,
		float offsetY,
		bool settled,
		DiceVerdictKind verdict,
		float pulseTime)
	{
		_number = number;
		_targetChance = Math.Clamp(targetChance, 1, 99);
		_tiltRadians = tiltRadians;
		_offsetY = offsetY;
		_settled = settled;
		_verdict = verdict;
		_pulseTime = pulseTime;
		QueueRedraw();
	}

	public override void _Draw()
	{
		Vector2 size = Size;
		if (size.X <= 10f || size.Y <= 10f)
		{
			return;
		}

		float radius = _compact ? 42f : 62f;
		Vector2 center = new(size.X * 0.5f, radius + 16f + _offsetY);

		Color accent = !_settled
			? StsColors.gold
			: _verdict switch
			{
				DiceVerdictKind.Success => StsColors.green,
				DiceVerdictKind.Fined => StsColors.orange,
				_ => StsColors.red
			};

		// 1) 落地冲击波光环与星芒粒子
		if (_settled && _pulseTime < 0.7f)
		{
			float wave = _pulseTime / 0.7f;
			float ringRadius = radius + wave * (_compact ? 44f : 68f);
			Color ringColor = new(accent.R, accent.G, accent.B, (1f - wave) * 0.65f);
			DrawArc(center, ringRadius, 0f, Mathf.Tau, 48, ringColor, 3.5f, antialiased: true);

			for (int i = 0; i < 8; i++)
			{
				float a = i * (Mathf.Tau / 8f) + wave * 0.35f;
				Vector2 p = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (radius * 0.9f + wave * 54f);
				DrawCircle(p, (1f - wave) * 4.5f, ringColor);
			}
		}

		// 2) 底部投影（随弹跳高度动态缩放）
		float shadowScale = Mathf.Clamp(1f + _offsetY / 45f, 0.65f, 1.05f);
		DrawCircle(
			new Vector2(size.X * 0.5f, radius * 2f + 22f),
			radius * 0.45f * shadowScale,
			new Color(0f, 0f, 0f, 0.35f));

		// 3) 多面体黄铜圣物骰（外八角 + 内切棱面线）
		Vector2[] outer = BuildRegularPolygon(center, radius, 8, _tiltRadians + Mathf.Pi / 8f);
		Vector2[] inner = BuildRegularPolygon(center, radius * 0.72f, 8, _tiltRadians + Mathf.Pi / 8f);

		Color bodyFill = _settled && _verdict == DiceVerdictKind.CombatTriggered
			? new Color("2B1216")
			: new Color("1D2330");
		Color innerFill = _settled && _verdict == DiceVerdictKind.Success
			? new Color("1A2F26")
			: new Color("262E3F");

		DrawColoredPolygon(outer, bodyFill);
		DrawColoredPolygon(inner, innerFill);

		Color facetLine = new(accent.R, accent.G, accent.B, 0.38f);
		for (int i = 0; i < 8; i++)
		{
			DrawLine(outer[i], inner[i], facetLine, 1.5f, antialiased: true);
		}

		DrawPolyline(CloseLoop(outer), accent, 3.2f, antialiased: true);
		DrawPolyline(CloseLoop(inner), new Color(accent.R, accent.G, accent.B, 0.55f), 1.6f, antialiased: true);

		// 4) 骰面数字（带塔 2 风格的厚重黑色描边）
		Font? drawFont = _font ?? ThemeDB.FallbackFont;
		if (drawFont != null)
		{
			int fontSize = _compact ? 34 : 48;
			string numText = _number.ToString();
			Vector2 textSize = drawFont.GetStringSize(numText, HorizontalAlignment.Center, -1, fontSize);
			Vector2 baseline = new(center.X - textSize.X * 0.5f, center.Y + textSize.Y * 0.30f);
			Color numColor = _settled ? accent : StsColors.cream;

			DrawStringOutline(drawFont, baseline, numText, HorizontalAlignment.Left, -1, fontSize, 8, Colors.Black);
			DrawString(drawFont, baseline, numText, HorizontalAlignment.Left, -1, fontSize, numColor);
		}

		// 5) 底部 1..100 成功/失败区间进度条 + 游标
		float barWidth = size.X - 24f;
		float barHeight = _compact ? 10f : 13f;
		float barX = 12f;
		float barY = size.Y - barHeight - 10f;

		float splitWidth = barWidth * (_targetChance / 100f);
		DrawRect(new Rect2(barX, barY, splitWidth, barHeight), new Color(StsColors.green.R, StsColors.green.G, StsColors.green.B, 0.72f));
		DrawRect(new Rect2(barX + splitWidth, barY, barWidth - splitWidth, barHeight), new Color(StsColors.red.R, StsColors.red.G, StsColors.red.B, 0.65f));
		DrawRect(new Rect2(barX, barY, barWidth, barHeight), new Color(StsColors.gold.R, StsColors.gold.G, StsColors.gold.B, 0.85f), filled: false, width: 1.8f);

		// 金色阈值分隔线
		DrawLine(new Vector2(barX + splitWidth, barY - 4f), new Vector2(barX + splitWidth, barY + barHeight + 4f), StsColors.gold, 2.5f);

		// 当前点数三角游标
		float pointerX = barX + barWidth * ((_number - 0.5f) / 100f);
		Vector2[] pointer =
		{
			new(pointerX, barY - 2f),
			new(pointerX - 7f, barY - 12f),
			new(pointerX + 7f, barY - 12f)
		};
		DrawColoredPolygon(pointer, _settled ? accent : StsColors.cream);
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

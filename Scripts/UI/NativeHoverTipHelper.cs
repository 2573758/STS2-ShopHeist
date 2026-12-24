using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Logging;

namespace ShopHeist.UI;

/// <summary>
/// 构造游戏原版 <see cref="HoverTip"/>，无缝拼接到商店商品的原生悬浮提示卡片列表中。
/// </summary>
internal static class NativeHoverTipHelper
{
	private static readonly PropertyInfo? TitleProp = AccessTools.Property(typeof(HoverTip), nameof(HoverTip.Title));
	private static readonly PropertyInfo? DescriptionProp = AccessTools.Property(typeof(HoverTip), nameof(HoverTip.Description));

	public static IHoverTip? CreateNativeTip(string id, string title, string description)
	{
		try
		{
			object boxed = new HoverTip { Id = id };
			TitleProp?.SetValue(boxed, title);
			DescriptionProp?.SetValue(boxed, description);
			return (HoverTip)boxed;
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 构建原生 HoverTip 失败: {e.Message}");
			return null;
		}
	}
}

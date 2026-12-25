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
	private static readonly FieldInfo? IdField = AccessTools.Field(typeof(HoverTip), "<Id>k__BackingField");
	private static readonly FieldInfo? TitleField = AccessTools.Field(typeof(HoverTip), "<Title>k__BackingField");
	private static readonly FieldInfo? DescriptionField = AccessTools.Field(typeof(HoverTip), "<Description>k__BackingField");

	public static IHoverTip? CreateNativeTip(string id, string title, string description)
	{
		try
		{
			object boxed = default(HoverTip);
			IdField?.SetValue(boxed, id);
			TitleField?.SetValue(boxed, title);
			DescriptionField?.SetValue(boxed, description);
			return (HoverTip)boxed;
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 构建原生 HoverTip 失败: {e.Message}");
			return null;
		}
	}
}

using Godot.Bridge;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using ShopHeist.Config;
using ShopHeist.Localization;
using ShopHeist.Rob;
using ShopHeist.State;
using ShopHeist.Steal;

namespace ShopHeist;

/// <summary>
/// Mod 入口：注册 Harmony 补丁、RitsuLib 本地化表、单局/全局持久化数据、ModSettings 配置页与联机网络动作。
/// </summary>
[ModInitializer(nameof(Init))]
public static class Entry
{
	public const string ModId = "ShopHeist";
	public const string HarmonyId = "com.2573758.ShopHeist";

	public static void Init()
	{
		var harmony = new Harmony(HarmonyId);
		harmony.PatchAll(typeof(Entry).Assembly);

		ScriptManagerBridge.LookupScriptsInAssembly(typeof(Entry).Assembly);

		// 先加载内嵌多语言表，让后续 ModSettings 面板直接使用 ModSettingsText.I18N
		ShopHeistText.Register();

		try
		{
			ShopHeistSettings.RegisterDataAndSettings();
		}
		catch (Exception e)
		{
			Log.Error($"[{ModId}] 注册全局配置或 RitsuLib ModSettings 失败: {e}");
		}

		try
		{
			ShopHeistRunData.Register();
		}
		catch (Exception e)
		{
			Log.Error($"[{ModId}] 注册单局持久化数据失败: {e}");
		}

		try
		{
			StealNetAction.Register();
			RobVoteNetAction.Register();
		}
		catch (Exception e)
		{
			Log.Error($"[{ModId}] 注册联机网络动作失败: {e}");
		}

		Log.Info($"[{ModId}] initialized (singleplayer & co-op)");
	}
}

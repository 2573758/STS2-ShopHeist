using MegaCrit.Sts2.Core.Logging;
using ShopHeist.Localization;
using STS2RitsuLib;
using STS2RitsuLib.Data;
using STS2RitsuLib.Settings;
using STS2RitsuLib.Utils.Persistence;

namespace ShopHeist.Config;

/// <summary>
/// 使用 RitsuLib ModDataStore + ModSettings 注册游戏内设置面板，
/// 无需手写 Godot 界面代码即可在原生设置菜单中动态调整偷窃概率、罚款比例、失手次数和戳商人阈值。
/// </summary>
internal static class ShopHeistSettings
{
	private const string DataKey = "config";
	private const string FileName = "shop_heist_config.json";

	private static ModDataStoreCache<ShopHeistConfig>? _cache;

	public static ShopHeistConfig Current => _cache?.Value ?? FallbackConfig;

	private static readonly ShopHeistConfig FallbackConfig = new();

	public static void RegisterDataAndSettings()
	{
		using (RitsuLibFramework.BeginModDataRegistration(Entry.ModId))
		{
			var store = RitsuLibFramework.GetDataStore(Entry.ModId);
			store.Register(
				key: DataKey,
				fileName: FileName,
				scope: SaveScope.Global,
				defaultFactory: static () => new ShopHeistConfig(),
				autoCreateIfMissing: true);

			_cache = store.CreateCache<ShopHeistConfig>(DataKey);
		}

		RitsuLibFramework.RegisterModSettings(Entry.ModId, page => page
			.WithModDisplayName(ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "商店大劫案" : "Shop Heist"))
			.WithTitle(ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "商店大劫案设置" : "Shop Heist Settings"))
			.WithDescription(ModSettingsText.Dynamic(() => ShopHeistText.IsChinese()
				? "配置偷窃骰子成功率、罚款机制与直接抢劫触发阈值。"
				: "Configure dice-stealing odds, fine escalation, and direct robbery thresholds."))
			.AddSection("general", section => section
				.WithTitle(ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "核心开关与规则" : "Core Rules"))
				.AddToggle(
					"enable_stealing",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "启用右键偷窃" : "Enable Right-Click Stealing"),
					Bind(c => c.EnableStealing, (c, v) => c.EnableStealing = v))
				.AddToggle(
					"enable_direct_robbery",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "启用频繁点击商人直接抢劫" : "Enable Direct Robbery"),
					Bind(c => c.EnableDirectRobbery, (c, v) => c.EnableDirectRobbery = v))
				.AddIntSlider(
					"steal_failures_before_combat",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "触发战斗的累计失手次数" : "Steal Failures Before Combat"),
					BindInt(c => c.StealFailuresBeforeCombat, (c, v) => c.StealFailuresBeforeCombat = v, 2),
					minValue: 1,
					maxValue: 5,
					step: 1)
				.AddIntSlider(
					"fine_cost_percent",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "首次失手罚款比例（商品原价%）" : "First Failure Fine (% of Cost)"),
					BindInt(c => c.FineCostPercent, (c, v) => c.FineCostPercent = v, 50),
					minValue: 10,
					maxValue: 100,
					step: 5,
					valueFormatter: static v => $"{v}%")
				.AddIntSlider(
					"min_fine_gold",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "最低罚款金币" : "Minimum Fine Gold"),
					BindInt(c => c.MinFineGold, (c, v) => c.MinFineGold = v, 30),
					minValue: 10,
					maxValue: 100,
					step: 5)
				.AddIntSlider(
					"steal_decay_per_item",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "同店每次偷成功后成功率递减" : "Success Chance Decay per Steal"),
					BindInt(c => c.StealSuccessDecayPerItem, (c, v) => c.StealSuccessDecayPerItem = v, 15),
					minValue: 0,
					maxValue: 40,
					step: 5,
					valueFormatter: static v => $"-{v}%")
				.AddIntSlider(
					"merchant_poke_threshold",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "直接抢劫所需点击商人次数" : "Merchant Pokes to Trigger Robbery"),
					BindInt(c => c.MerchantPokeThreshold, (c, v) => c.MerchantPokeThreshold = v, 5),
					minValue: 2,
					maxValue: 10,
					step: 1))
			.AddSection("odds", section => section
				.WithTitle(ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "基础偷窃成功率（按稀有度）" : "Base Steal Odds by Rarity"))
				.AddIntSlider(
					"common_card_odds",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "普通卡牌" : "Common Card"),
					BindInt(c => c.CommonCardStealChance, (c, v) => c.CommonCardStealChance = v, 70),
					minValue: 5, maxValue: 95, step: 5, valueFormatter: static v => $"{v}%")
				.AddIntSlider(
					"uncommon_card_odds",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "罕见卡牌" : "Uncommon Card"),
					BindInt(c => c.UncommonCardStealChance, (c, v) => c.UncommonCardStealChance = v, 50),
					minValue: 5, maxValue: 95, step: 5, valueFormatter: static v => $"{v}%")
				.AddIntSlider(
					"rare_card_odds",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "稀有卡牌" : "Rare Card"),
					BindInt(c => c.RareCardStealChance, (c, v) => c.RareCardStealChance = v, 35),
					minValue: 5, maxValue: 95, step: 5, valueFormatter: static v => $"{v}%")
				.AddIntSlider(
					"common_relic_odds",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "普通遗物" : "Common Relic"),
					BindInt(c => c.CommonRelicStealChance, (c, v) => c.CommonRelicStealChance = v, 50),
					minValue: 5, maxValue: 95, step: 5, valueFormatter: static v => $"{v}%")
				.AddIntSlider(
					"uncommon_relic_odds",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "罕见遗物" : "Uncommon Relic"),
					BindInt(c => c.UncommonRelicStealChance, (c, v) => c.UncommonRelicStealChance = v, 35),
					minValue: 5, maxValue: 95, step: 5, valueFormatter: static v => $"{v}%")
				.AddIntSlider(
					"rare_relic_odds",
					ModSettingsText.Dynamic(() => ShopHeistText.IsChinese() ? "稀有 / 商店遗物" : "Rare / Shop Relic"),
					BindInt(c => c.RareRelicStealChance, (c, v) =>
					{
						c.RareRelicStealChance = v;
						c.ShopRelicStealChance = v;
					}, 20),
					minValue: 5, maxValue: 95, step: 5, valueFormatter: static v => $"{v}%")));

		Log.Info($"[{Entry.ModId}] 全局配置与 RitsuLib 设置面板已注册");
	}

	private static IModSettingsValueBinding<bool> Bind(
		Func<ShopHeistConfig, bool> getter,
		Action<ShopHeistConfig, bool> setter)
	{
		return ModSettingsBindings.Global(Entry.ModId, DataKey, getter, setter);
	}

	private static IModSettingsValueBinding<int> BindInt(
		Func<ShopHeistConfig, int> getter,
		Action<ShopHeistConfig, int> setter,
		int defaultValue)
	{
		return ModSettingsBindings.WithDefault(
			ModSettingsBindings.Global(Entry.ModId, DataKey, getter, setter),
			() => defaultValue);
	}
}

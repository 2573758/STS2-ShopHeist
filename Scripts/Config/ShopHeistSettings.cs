using MegaCrit.Sts2.Core.Logging;
using ShopHeist.Localization;
using STS2RitsuLib;
using STS2RitsuLib.Data;
using STS2RitsuLib.Settings;
using STS2RitsuLib.Utils;
using STS2RitsuLib.Utils.Persistence;

namespace ShopHeist.Config;

/// <summary>
/// 使用 RitsuLib ModDataStore + ModSettings + I18N 注册游戏内原生设置页，
/// 自动支持简体中文 / 繁体中文 / 英文实时切换。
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
			.WithModDisplayName(Text("mod.display_name", "商店大劫案"))
			.WithTitle(Text("settings.title", "商店大劫案设置"))
			.WithDescription(Text("settings.description", "配置偷窃骰子成功率、罚款机制、骰子动画表现与直接抢劫阈值。"))
			.AddSection("general", section => section
				.WithTitle(Text("settings.section.general", "核心开关与规则"))
				.AddToggle(
					"enable_stealing",
					Text("settings.enable_stealing", "启用右键偷窃"),
					Bind(c => c.EnableStealing, (c, v) => c.EnableStealing = v))
				.AddToggle(
					"enable_direct_robbery",
					Text("settings.enable_direct_robbery", "启用频繁点击商人直接抢劫"),
					Bind(c => c.EnableDirectRobbery, (c, v) => c.EnableDirectRobbery = v))
				.AddIntSlider(
					"steal_failures_before_combat",
					Text("settings.steal_failures_before_combat", "触发战斗的累计失手次数"),
					BindInt(c => c.StealFailuresBeforeCombat, (c, v) => c.StealFailuresBeforeCombat = v, 2),
					minValue: 1,
					maxValue: 5,
					step: 1)
				.AddIntSlider(
					"fine_cost_percent",
					Text("settings.fine_cost_percent", "首次失手罚款比例（商品原价%）"),
					BindInt(c => c.FineCostPercent, (c, v) => c.FineCostPercent = v, 50),
					minValue: 10,
					maxValue: 100,
					step: 5,
					valueFormatter: static v => $"{v}%")
				.AddIntSlider(
					"min_fine_gold",
					Text("settings.min_fine_gold", "最低罚款金币"),
					BindInt(c => c.MinFineGold, (c, v) => c.MinFineGold = v, 30),
					minValue: 10,
					maxValue: 100,
					step: 5)
				.AddIntSlider(
					"steal_decay_per_item",
					Text("settings.steal_decay_per_item", "同店每次偷成功后成功率递减"),
					BindInt(c => c.StealSuccessDecayPerItem, (c, v) => c.StealSuccessDecayPerItem = v, 15),
					minValue: 0,
					maxValue: 40,
					step: 5,
					valueFormatter: static v => $"-{v}%")
				.AddIntSlider(
					"merchant_poke_threshold",
					Text("settings.merchant_poke_threshold", "直接抢劫所需点击商人次数"),
					BindInt(c => c.MerchantPokeThreshold, (c, v) => c.MerchantPokeThreshold = v, 5),
					minValue: 2,
					maxValue: 10,
					step: 1))
			.AddSection("visuals", section => section
				.WithTitle(Text("settings.section.visuals", "骰子演出与表现"))
				.AddToggle(
					"enable_dice_animation",
					Text("settings.enable_dice_animation", "启用原生风格 D100 骰子动画"),
					Bind(c => c.EnableDiceAnimation, (c, v) => c.EnableDiceAnimation = v))
				.AddChoice(
					"dice_style",
					Text("settings.dice_style", "骰子动画样式"),
					ModSettingsBindings.WithDefault(
						ModSettingsBindings.Global<ShopHeistConfig, string>(Entry.ModId, DataKey, c => c.DiceStyle, (c, v) => c.DiceStyle = v),
						() => ShopHeistConfig.DiceStyle3DD20),
					new ModSettingsChoiceOption<string>[]
					{
						new(ShopHeistConfig.DiceStyle3DD20, Text("settings.dice_style.d20_3d", "3D 圣物二十面骰")),
						new(ShopHeistConfig.DiceStyle3DD10Pair, Text("settings.dice_style.d10x2_3d", "3D 双百分骰 (D10×2)")),
						new(ShopHeistConfig.DiceStyleClassic2D, Text("settings.dice_style.classic_2d", "2D 黄铜圣物骰"))
					})
				.AddToggle(
					"fast_dice_animation",
					Text("settings.fast_dice_animation", "极速骰子模式（缩短滚动时间）"),
					Bind(c => c.FastDiceAnimation, (c, v) => c.FastDiceAnimation = v))
				.AddToggle(
					"show_teammate_dice",
					Text("settings.show_teammate_dice", "联机时在顶部显示队友偷窃骰子播报"),
					Bind(c => c.ShowTeammateDiceOverlay, (c, v) => c.ShowTeammateDiceOverlay = v)))
			.AddSection("odds", section => section
				.WithTitle(Text("settings.section.odds", "基础偷窃成功率（按稀有度）"))
				.AddIntSlider(
					"common_card_odds",
					Text("settings.common_card_odds", "普通卡牌"),
					BindInt(c => c.CommonCardStealChance, (c, v) => c.CommonCardStealChance = v, 70),
					minValue: 5, maxValue: 95, step: 5, valueFormatter: static v => $"{v}%")
				.AddIntSlider(
					"uncommon_card_odds",
					Text("settings.uncommon_card_odds", "罕见卡牌"),
					BindInt(c => c.UncommonCardStealChance, (c, v) => c.UncommonCardStealChance = v, 50),
					minValue: 5, maxValue: 95, step: 5, valueFormatter: static v => $"{v}%")
				.AddIntSlider(
					"rare_card_odds",
					Text("settings.rare_card_odds", "稀有卡牌"),
					BindInt(c => c.RareCardStealChance, (c, v) => c.RareCardStealChance = v, 35),
					minValue: 5, maxValue: 95, step: 5, valueFormatter: static v => $"{v}%")
				.AddIntSlider(
					"common_relic_odds",
					Text("settings.common_relic_odds", "普通遗物"),
					BindInt(c => c.CommonRelicStealChance, (c, v) => c.CommonRelicStealChance = v, 50),
					minValue: 5, maxValue: 95, step: 5, valueFormatter: static v => $"{v}%")
				.AddIntSlider(
					"uncommon_relic_odds",
					Text("settings.uncommon_relic_odds", "罕见遗物"),
					BindInt(c => c.UncommonRelicStealChance, (c, v) => c.UncommonRelicStealChance = v, 35),
					minValue: 5, maxValue: 95, step: 5, valueFormatter: static v => $"{v}%")
				.AddIntSlider(
					"rare_relic_odds",
					Text("settings.rare_relic_odds", "稀有 / 商店遗物"),
					BindInt(c => c.RareRelicStealChance, (c, v) =>
					{
						c.RareRelicStealChance = v;
						c.ShopRelicStealChance = v;
					}, 20),
					minValue: 5, maxValue: 95, step: 5, valueFormatter: static v => $"{v}%")));

		Log.Info($"[{Entry.ModId}] 全局配置与 RitsuLib 设置面板已注册");
	}

	private static ModSettingsText Text(string key, string fallback)
	{
		I18N? table = ShopHeistText.Table;
		return table != null
			? ModSettingsText.I18N(table, key, fallback)
			: ModSettingsText.Literal(fallback);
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

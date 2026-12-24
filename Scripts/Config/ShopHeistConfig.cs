namespace ShopHeist.Config;

/// <summary>
/// Mod 全局可调参数（通过 RitsuLib ModDataStore 持久化，并映射到游戏内 ModSettings 界面）。
/// </summary>
public sealed class ShopHeistConfig
{
	/// <summary>启用右键商品偷窃功能。</summary>
	public bool EnableStealing { get; set; } = true;

	/// <summary>启用频繁点击商人直接抢劫功能。</summary>
	public bool EnableDirectRobbery { get; set; } = true;

	/// <summary>
	/// 本店累计失手几次后全队进入商人战斗。
	/// 默认 2：第 1 次失手扣罚款警告；第 2 次失手（含队友或本人再次失手）触发全队战斗。
	/// </summary>
	public int StealFailuresBeforeCombat { get; set; } = 2;

	/// <summary>每在本店成功偷取 1 次，全队后续在本店偷窃的成功率递减百分比。</summary>
	public int StealSuccessDecayPerItem { get; set; } = 15;

	/// <summary>偷窃成功率的最低保底百分比。</summary>
	public int MinStealChance { get; set; } = 5;

	/// <summary>首次偷窃失手的罚款比例（按商品原价的百分比计算）。</summary>
	public int FineCostPercent { get; set; } = 50;

	/// <summary>首次偷窃失手的最低罚款金币数。</summary>
	public int MinFineGold { get; set; } = 30;

	/// <summary>频繁点击商人达到此次数后，弹出“是否抢劫商人”原生确认窗。</summary>
	public int MerchantPokeThreshold { get; set; } = 5;

	/// <summary>点击商人的连续统计窗口（秒）；超过该时间未再戳商人则重置警告进度。</summary>
	public int MerchantPokeWindowSeconds { get; set; } = 12;

	// ---- 各稀有度基础偷窃成功率（%） ----

	public int CommonCardStealChance { get; set; } = 70;
	public int UncommonCardStealChance { get; set; } = 50;
	public int RareCardStealChance { get; set; } = 35;

	public int CommonRelicStealChance { get; set; } = 50;
	public int UncommonRelicStealChance { get; set; } = 35;
	public int RareRelicStealChance { get; set; } = 20;
	public int ShopRelicStealChance { get; set; } = 20;

	public int CommonPotionStealChance { get; set; } = 75;
	public int UncommonPotionStealChance { get; set; } = 60;
	public int RarePotionStealChance { get; set; } = 40;

	public const string DiceStyle3DD20 = "d20_3d";
	public const string DiceStyle3DD10Pair = "d10x2_3d";
	public const string DiceStyleClassic2D = "classic_2d";

	/// <summary>启用原生风格 D100 骰子滚动动画。</summary>
	public bool EnableDiceAnimation { get; set; } = true;

	/// <summary>骰子动画外观样式：3D 圣物二十面骰 / 3D 双百分骰 (D10×2) / 2D 黄铜圣物骰。</summary>
	public string DiceStyle { get; set; } = DiceStyle3DD20;

	/// <summary>极速骰子动画模式（大幅缩短滚动与停留时间）。</summary>
	public bool FastDiceAnimation { get; set; } = false;

	/// <summary>联机时队友偷窃也在屏幕顶部显示紧凑骰子播报（触发开战时必定显示）。</summary>
	public bool ShowTeammateDiceOverlay { get; set; } = true;

	/// <summary>原版气泡显示时长（秒）。</summary>
	public double BubbleDurationSeconds { get; set; } = 2.6;
}

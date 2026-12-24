namespace ShopHeist.Combat;

/// <summary>
/// 商店引发的商人战斗类型，用于区分战后结算与存档行为：
/// - <see cref="StealCaught"/>：偷窃失手触发，战后将罚款与失手商品作为战斗奖励，领奖后直接离开商店节点。
/// - <see cref="DirectRob"/>：直接抢劫触发，战后返回原商店，本店全商品 0 元，本层后续商店无商人。
/// </summary>
public enum ShopCombatMode
{
	None = 0,
	StealCaught = 1,
	DirectRob = 2
}

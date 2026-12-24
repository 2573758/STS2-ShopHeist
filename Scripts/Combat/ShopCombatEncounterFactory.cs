using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Runs;

namespace ShopHeist.Combat;

/// <summary>
/// 【战斗内容扩展点】构建商人战斗所使用的遭遇战模型。
///
/// 当前默认复用游戏原版的假商人遭遇战（<see cref="FakeMerchantEventEncounter"/>），
/// 后续如果你设计了专属的商人 Boss 数值、招式、按层数成长或区分「偷窃抓包 / 直接抢劫」的战斗形态，
/// 只需在此处替换或注册自定义遭遇战即可，无需改动商店、偷窃与联机同步代码。
/// </summary>
public static class ShopCombatEncounterFactory
{
	/// <summary>
	/// 可选的自定义遭遇战提供器；返回 null 时自动回退到原版商人遭遇战。
	/// </summary>
	public static Func<ShopCombatMode, RunState, EncounterModel?>? CustomEncounterProvider { get; set; }

	public static EncounterModel CreateEncounter(ShopCombatMode mode, RunState runState)
	{
		EncounterModel? custom = CustomEncounterProvider?.Invoke(mode, runState);
		if (custom != null)
		{
			return custom;
		}

		return ModelDb.Encounter<FakeMerchantEventEncounter>().ToMutable();
	}
}

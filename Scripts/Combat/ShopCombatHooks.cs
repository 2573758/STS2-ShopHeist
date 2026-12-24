using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace ShopHeist.Combat;

/// <summary>
/// 【战斗内机制扩展点】用于承接未来在商人战斗中新增的机制（如战斗内逃跑、惩罚结算、商人特殊词条等）。
///
/// 目前保留清晰生命周期回调，不侵入原版战斗循环；等你敲定战斗内具体玩法后，
/// 可以直接把逃跑按钮（复用原生战斗按钮）与逃跑网络动作挂接到此处。
/// </summary>
public static class ShopCombatHooks
{
	public static event Action<ShopCombatMode, CombatRoom, RunState>? OnShopCombatLaunching;
	public static event Action<ShopCombatMode, CombatState>? OnShopCombatEnded;

	internal static void NotifyCombatLaunching(ShopCombatMode mode, CombatRoom combatRoom, RunState runState)
	{
		Log.Info($"[{Entry.ModId}] 商人战斗启动（模式={mode}，返回原商店={combatRoom.ShouldResumeParentEventAfterCombat}）");
		OnShopCombatLaunching?.Invoke(mode, combatRoom, runState);
	}

	internal static void NotifyCombatEnded(ShopCombatMode mode, CombatState combatState)
	{
		Log.Info($"[{Entry.ModId}] 商人战斗结束（模式={mode}）");
		OnShopCombatEnded?.Invoke(mode, combatState);
	}
}

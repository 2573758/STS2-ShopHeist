using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves;
using ShopHeist.Combat;
using ShopHeist.State;

namespace ShopHeist.Patches;

/// <summary>
/// 仅在“直接抢劫”战斗胜利瞬间跳过自动存档（改为回到免费商店后再存档，避免读档回到空战斗房）。
/// 偷窃失手触发的战斗（<see cref="ShopCombatMode.StealCaught"/>）本身就是领完战斗奖励后直接离开节点，
/// 因此保留原版战后存档逻辑，不做拦截。
/// </summary>
[HarmonyPatch(typeof(SaveManager), nameof(SaveManager.SaveRun), new[] { typeof(AbstractRoom), typeof(bool) })]
internal static class SkipVictorySavePatch
{
	private static bool Prefix(AbstractRoom? __0, ref Task __result)
	{
		if (ShopSessionState.ActiveCombatMode == ShopCombatMode.DirectRob
		    && __0 is CombatRoom { IsPreFinished: true })
		{
			Log.Info($"[{Entry.ModId}] 直接抢劫胜利：跳过战斗结束存档（将在返回免费商店后保存）");
			__result = Task.CompletedTask;
			return false;
		}

		return true;
	}
}

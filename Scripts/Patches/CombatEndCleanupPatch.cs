using HarmonyLib;
using MegaCrit.Sts2.Core.Rooms;
using ShopHeist.Combat;
using ShopHeist.State;

namespace ShopHeist.Patches;

/// <summary>
/// 战斗结束生命周期通知与状态清理（为未来扩展战斗内机制预留入口）。
/// </summary>
[HarmonyPatch(typeof(CombatRoom), nameof(CombatRoom.OnCombatEnded))]
internal static class CombatEndCleanupPatch
{
	private static void Postfix(CombatRoom __instance)
	{
		ShopCombatMode mode = ShopSessionState.ActiveCombatMode;
		if (mode == ShopCombatMode.None)
		{
			return;
		}

		ShopCombatHooks.NotifyCombatEnded(mode, __instance.CombatState);

		// StealCaught 战后不回到商店，直接清空战斗模式；DirectRob 由 MerchantRoomResumePatch 消费后清空
		if (mode == ShopCombatMode.StealCaught)
		{
			ShopSessionState.ClearCombatState();
		}
	}
}

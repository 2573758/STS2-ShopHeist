using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Runs;
using ShopHeist.State;

namespace ShopHeist.Patches;

/// <summary>
/// 读档重进免费商店时，跳过重复的地图节点历史写入。
/// </summary>
[HarmonyPatch]
internal static class ReloadIntoFreeShopPatch
{
	[HarmonyPatch(typeof(RunManager), nameof(RunManager.LoadIntoLatestMapCoord))]
	[HarmonyPrefix]
	private static void LoadIntoLatestMapCoord_Prefix(RunManager __instance)
	{
		RunState? state = __instance.DebugOnlyGetState();
		bool freeShopReload = state != null && ShopHeistRunData.IsFreeShopHere(state);
		ShopSessionState.SuppressHistoryAppend = freeShopReload;

		if (freeShopReload)
		{
			Log.Info($"[{Entry.ModId}] 读档检测：正在恢复免费商店节点");
		}
	}

	[HarmonyPatch(typeof(RunState), nameof(RunState.AppendToMapPointHistory))]
	[HarmonyPrefix]
	private static bool AppendToMapPointHistory_Prefix()
	{
		if (!ShopSessionState.SuppressHistoryAppend)
		{
			return true;
		}

		ShopSessionState.SuppressHistoryAppend = false;
		return false;
	}
}

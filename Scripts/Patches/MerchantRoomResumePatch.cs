using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using ShopHeist.State;

namespace ShopHeist.Patches;

/// <summary>
/// 补全原版 <see cref="MerchantRoom.Resume"/>（原版直接抛 NotImplementedException）。
/// 仅在“直接抢劫”胜利后触发：重新创建原版 <see cref="NStandardMerchantRoom"/>，
/// 货架原样保留、所有商品 0 元，并在免费商店节点保存一次存档。
/// （偷窃失手触发的战斗走 ShouldResumeParentEventAfterCombat = false，领奖后直接离开节点，不会进入此处。）
/// </summary>
[HarmonyPatch(typeof(MerchantRoom), nameof(MerchantRoom.Resume))]
internal static class MerchantRoomResumePatch
{
	private static bool Prefix(MerchantRoom __instance, AbstractRoom __0, IRunState? __1, ref Task __result)
	{
		if (!ShopSessionState.TryConsumeDirectRobResume(__instance))
		{
			return true;
		}

		__result = ReopenFreeShopAsync(__1);
		return false;
	}

	private static async Task ReopenFreeShopAsync(IRunState? runState)
	{
		try
		{
			await PreloadManager.LoadRoomMerchantAssets();

			IReadOnlyList<Player> players = runState?.Players ?? Array.Empty<Player>();
			NRun.Instance?.SetCurrentRoom(NStandardMerchantRoom.Create(players));
			NMapScreen.Instance?.SetTravelEnabled(true);

			Log.Info($"[{Entry.ModId}] 直接抢劫战斗胜利，已返回原免费商店");

			await SaveManager.Instance.SaveRun(null, saveProgress: false);
			Log.Info($"[{Entry.ModId}] 已在免费商店内存档");
		}
		catch (Exception e)
		{
			Log.Error($"[{Entry.ModId}] 返回免费商店失败: {e}");
		}
	}
}

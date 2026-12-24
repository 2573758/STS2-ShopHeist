using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using ShopHeist.State;

namespace ShopHeist.Patches;

/// <summary>
/// 1. 直接抢劫胜利后的免费商店内，所有商品（含删卡服务）价格归零；
/// 2. 免费商店内以及“偷窃成功拿走商品”瞬间禁用 TheCourier 补货，防止无限白嫖。
/// </summary>
[HarmonyPatch]
internal static class ShopZeroPricePatch
{
	private static bool IsFreeShop(IRunState? runState)
	{
		return runState?.CurrentRoom is MerchantRoom && ShopHeistRunData.IsFreeShopHere(runState);
	}

	[HarmonyPatch(typeof(Hook), nameof(Hook.ModifyMerchantPrice))]
	[HarmonyPostfix]
	private static void ModifyMerchantPrice_Postfix(IRunState __0, MerchantEntry __2, ref decimal __result)
	{
		if (__result <= 0m)
		{
			return;
		}

		if (IsFreeShop(__0))
		{
			__result = 0m;
		}
	}

	[HarmonyPatch(typeof(Hook), nameof(Hook.ShouldRefillMerchantEntry))]
	[HarmonyPostfix]
	private static void ShouldRefillMerchantEntry_Postfix(IRunState __0, ref bool __result)
	{
		if (!__result)
		{
			return;
		}

		if (ShopSessionState.SuppressRefillForSteal || IsFreeShop(__0))
		{
			__result = false;
		}
	}
}

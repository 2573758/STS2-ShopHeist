using System.Reflection;
using System.Text;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Runs;
using ShopHeist.Config;
using ShopHeist.State;

namespace ShopHeist.Steal;

public enum StealItemKind
{
	Card = 0,
	Relic = 1,
	Potion = 2
}

/// <summary>
/// 偷窃概率、罚款额与联机确定性骰子计算器。
/// </summary>
internal static class StealOddsCalculator
{
	/// <summary>按卡牌/遗物/药水稀有度与本店已成功偷窃次数，计算本次偷窃成功率（%）。</summary>
	public static int CalculateSuccessChance(MerchantEntry entry, CurrentShopTracker tracker)
	{
		ShopHeistConfig cfg = ShopHeistSettings.Current;
		int baseChance = entry switch
		{
			MerchantCardEntry cardEntry when cardEntry.CreationResult?.Card is { } card => card.Rarity switch
			{
				CardRarity.Rare => cfg.RareCardStealChance,
				CardRarity.Uncommon => cfg.UncommonCardStealChance,
				_ => cfg.CommonCardStealChance
			},
			MerchantRelicEntry relicEntry when relicEntry.Model is { } relic => relic.Rarity switch
			{
				RelicRarity.Rare => cfg.RareRelicStealChance,
				RelicRarity.Shop => cfg.ShopRelicStealChance,
				RelicRarity.Uncommon => cfg.UncommonRelicStealChance,
				_ => cfg.CommonRelicStealChance
			},
			MerchantPotionEntry potionEntry when potionEntry.Model is { } potion => potion.Rarity switch
			{
				PotionRarity.Rare => cfg.RarePotionStealChance,
				PotionRarity.Uncommon => cfg.UncommonPotionStealChance,
				_ => cfg.CommonPotionStealChance
			},
			_ => cfg.CommonCardStealChance
		};

		int decayed = baseChance - tracker.SuccessfulSteals * cfg.StealSuccessDecayPerItem;
		return Math.Clamp(decayed, cfg.MinStealChance, 95);
	}

	/// <summary>计算单次失手罚款金额（按商品原价百分比，保底 MinFineGold）。</summary>
	public static int CalculateFineGold(int originalCost)
	{
		ShopHeistConfig cfg = ShopHeistSettings.Current;
		int proportional = (int)Math.Ceiling(originalCost * (cfg.FineCostPercent / 100.0));
		return Math.Max(cfg.MinFineGold, proportional);
	}

	/// <summary>
	/// 确定性掷 1~100 骰子：不消耗游戏原版 RNG 序列（避免破坏原版出牌/掉落同步），
	/// 且所有联机端对同一动作必定算出完全相同的点数。
	/// </summary>
	public static int RollDeterministicD100(
		RunState state,
		int actIndex,
		int col,
		int row,
		int attemptSequence,
		ulong thiefNetId,
		string modelId)
	{
		string seedToken = ResolveRunSeedToken(state);
		string input = $"{seedToken}|{actIndex}|{col}|{row}|{attemptSequence}|{thiefNetId}|{modelId}";

		// FNV-1a 64-bit + SplitMix64 终混，分布均匀且跨平台完全确定
		ulong hash = 14695981039346656037UL;
		byte[] bytes = Encoding.UTF8.GetBytes(input);
		foreach (byte b in bytes)
		{
			hash ^= b;
			hash *= 1099511628211UL;
		}

		hash ^= hash >> 30;
		hash *= 0xbf58476d1ce4e5b9UL;
		hash ^= hash >> 27;
		hash *= 0x94d049bb133111ebUL;
		hash ^= hash >> 31;

		return (int)(hash % 100UL) + 1;
	}

	private static string ResolveRunSeedToken(RunState state)
	{
		try
		{
			PropertyInfo? rngProp = state.GetType().GetProperty("Rng");
			object? rngSet = rngProp?.GetValue(state);
			if (rngSet != null)
			{
				PropertyInfo? stringSeedProp = rngSet.GetType().GetProperty("StringSeed");
				if (stringSeedProp?.GetValue(rngSet) is string s && !string.IsNullOrEmpty(s))
				{
					return s;
				}

				PropertyInfo? seedProp = rngSet.GetType().GetProperty("Seed");
				if (seedProp?.GetValue(rngSet) is { } seedVal)
				{
					return seedVal.ToString() ?? "0";
				}
			}
		}
		catch
		{
			// 忽略反射异常，回退到稳定默认值
		}

		return $"players:{state.Players.Count}";
	}
}

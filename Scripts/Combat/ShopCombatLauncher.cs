using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using ShopHeist.State;
using ShopHeist.Steal;

namespace ShopHeist.Combat;

/// <summary>
/// 统一启动商人战斗：
/// - <see cref="LaunchDirectRobbery"/>：直接抢劫 → 战后回到原商店，本店 0 元，本层后续无商人。
/// - <see cref="LaunchStealCaughtCombat"/>：偷窃翻脸 → 将没收罚款与目标商品作为原版战斗奖励，领奖后直接离开商店节点。
/// </summary>
internal static class ShopCombatLauncher
{
	/// <summary>启动“直接抢劫”商人战斗（战后返回本店免费拿货）。</summary>
	public static void LaunchDirectRobbery(RunManager runManager, RunState state, MerchantRoom shop)
	{
		ShopSessionState.EnsureRun(state);
		ShopSessionState.BeginDirectRobCombat(shop);
		ShopHeistRunData.MarkCurrentActRobbed(state);

		EncounterModel encounter = ShopCombatEncounterFactory.CreateEncounter(ShopCombatMode.DirectRob, state);
		var combatRoom = new CombatRoom(encounter, state)
		{
			ShouldResumeParentEventAfterCombat = true
		};

		ShopCombatHooks.NotifyCombatLaunching(ShopCombatMode.DirectRob, combatRoom, state);

		// 不在网络动作内 await 房间切换，避免动作队列自锁（与原版事件战斗同步模型一致）
		TaskHelper.RunSafely(runManager.EnterRoomWithoutExitingCurrentRoom(combatRoom, fadeToBlack: true));
	}

	/// <summary>
	/// 启动“偷窃失手翻脸”商人战斗：
	/// 1. ShouldResumeParentEventAfterCombat = false → 领完战斗奖励点继续直接离开节点打开大地图；
	/// 2. 将本商店所有被罚走的金币按玩家加入原版 GoldReward(wasGoldStolenBack: true)；
	/// 3. 将导致开战的目标商品（遗物/卡牌/药水）加入窃贼的战斗奖励。
	/// </summary>
	public static void LaunchStealCaughtCombat(
		RunManager runManager,
		RunState state,
		CurrentShopTracker tracker,
		Player thief,
		StealAttemptPayload payload)
	{
		ShopSessionState.EnsureRun(state);
		ShopSessionState.BeginStealCaughtCombat();

		EncounterModel encounter = ShopCombatEncounterFactory.CreateEncounter(ShopCombatMode.StealCaught, state);
		var combatRoom = new CombatRoom(encounter, state)
		{
			ShouldResumeParentEventAfterCombat = false
		};

		// 1) 把本店被商人没收的罚款全部作为原版“被偷走的金币”奖励放回对应玩家战利品里
		foreach (Player player in state.Players)
		{
			if (tracker.FinedGoldByPlayer.TryGetValue(player.NetId, out int finedGold) && finedGold > 0)
			{
				combatRoom.AddExtraReward(player, new GoldReward(finedGold, player, wasGoldStolenBack: true));
				Log.Info($"[{Entry.ModId}] 已为玩家 {player.NetId} 添加罚款返还奖励：{finedGold} 金币");
			}
		}

		// 2) 把触发战斗的那件遗物 / 卡牌 / 药水作为战利品奖励放进窃贼的奖励列表
		Reward? stolenItemReward = BuildStolenItemReward(state, payload, thief);
		if (stolenItemReward != null)
		{
			combatRoom.AddExtraReward(thief, stolenItemReward);
			Log.Info($"[{Entry.ModId}] 已为玩家 {thief.NetId} 添加目标商品奖励：{payload.ItemKind} {payload.ModelId}");
		}

		ShopCombatHooks.NotifyCombatLaunching(ShopCombatMode.StealCaught, combatRoom, state);

		TaskHelper.RunSafely(runManager.EnterRoomWithoutExitingCurrentRoom(combatRoom, fadeToBlack: true));
	}

	private static Reward? BuildStolenItemReward(RunState state, StealAttemptPayload payload, Player thief)
	{
		if (string.IsNullOrWhiteSpace(payload.ModelId))
		{
			return null;
		}

		try
		{
			ModelId id = ModelId.Deserialize(payload.ModelId);
			switch (payload.ItemKind)
			{
				case StealItemKind.Relic:
				{
					RelicModel? canonical = ModelDb.GetByIdOrNull<RelicModel>(id);
					if (canonical == null)
					{
						return null;
					}

					return new RelicReward(canonical.ToMutable(), thief);
				}
				case StealItemKind.Card:
				{
					CardModel? canonical = ModelDb.GetByIdOrNull<CardModel>(id);
					if (canonical == null)
					{
						return null;
					}

					// 使用 RunState.CreateCard 绑定 Owner 并触发 AfterCreated()，确保 CardCmd.Upgrade 与奖励拾取完全安全
					CardModel mutableCard = state.CreateCard(canonical, thief);
					for (int i = 0; i < payload.UpgradeLevel && mutableCard.IsUpgradable; i++)
					{
						CardCmd.Upgrade(mutableCard, CardPreviewStyle.None);
					}

					var rerollOptions = new CardCreationOptions(
						new[] { thief.Character.CardPool },
						CardCreationSource.Other,
						CardRarityOddsType.Uniform);
					return new CardReward(new[] { mutableCard }, CardCreationSource.Other, thief, rerollOptions);
				}
				case StealItemKind.Potion:
				{
					PotionModel? canonical = ModelDb.GetByIdOrNull<PotionModel>(id);
					if (canonical == null)
					{
						return null;
					}

					return new PotionReward(canonical.ToMutable(), thief);
				}
				default:
					return null;
			}
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 构建目标商品奖励失败 ({payload.ItemKind} {payload.ModelId}): {e.Message}");
			return null;
		}
	}
}

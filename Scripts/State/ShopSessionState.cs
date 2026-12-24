using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using ShopHeist.Combat;

namespace ShopHeist.State;

/// <summary>
/// 某一家商店节点内的瞬时状态（偷窃计数、失手次数、各玩家罚款池、抢劫投票）。
/// 切换商店节点或开新局时自动重置。
/// </summary>
internal sealed class CurrentShopTracker
{
	public int ActIndex { get; init; } = -1;
	public int Col { get; init; } = -1;
	public int Row { get; init; } = -1;

	/// <summary>本店累计偷窃尝试序号（用于全端确定性掷骰子种子）。</summary>
	public int StealAttemptSequence { get; set; }

	/// <summary>本店累计偷窃成功次数（每次成功降低本店后续偷窃概率）。</summary>
	public int SuccessfulSteals { get; set; }

	/// <summary>本店全队累计偷窃失手次数（第 1 次罚款警告，达到阈值进入战斗）。</summary>
	public int FailedSteals { get; set; }

	/// <summary>
	/// 本店没收金库：记录每位玩家（按 NetId）因偷窃失手被罚走的金币总额。
	/// 偷窃战斗胜利后按玩家各自生成原版 GoldReward(wasGoldStolenBack: true) 退还。
	/// </summary>
	public Dictionary<ulong, int> FinedGoldByPlayer { get; } = new();

	/// <summary>当前正在进行的联机抢劫投票（null 表示无进行中的投票）。</summary>
	public ActiveRobVote? RobVote { get; set; }

	/// <summary>本店是否已经触发战斗（防止并发网络动作重复开战）。</summary>
	public bool CombatTriggered { get; set; }

	/// <summary>本地是否正在播放一次偷窃骰子动画（防止连点叠加弹出确认框）。</summary>
	public bool StealAnimationInProgress { get; set; }

	public bool Matches(int act, MapCoord? coord)
	{
		return coord is MapCoord c && ActIndex == act && Col == c.col && Row == c.row;
	}

	public void AddFine(ulong playerNetId, int amount)
	{
		if (amount <= 0)
		{
			return;
		}

		FinedGoldByPlayer.TryGetValue(playerNetId, out int existing);
		FinedGoldByPlayer[playerNetId] = existing + amount;
	}

	public int GetTotalFinedGold()
	{
		int total = 0;
		foreach (int amount in FinedGoldByPlayer.Values)
		{
			total += amount;
		}
		return total;
	}
}

/// <summary>联机直接抢劫投票会话。</summary>
internal sealed class ActiveRobVote
{
	public ulong ProposerNetId { get; init; }
	public HashSet<ulong> ApprovedNetIds { get; } = new();
}

/// <summary>
/// 单局内存态管理：追踪当前局引用、商店瞬时状态、免费商店镜像与当前商人战斗模式。
/// </summary>
internal static class ShopSessionState
{
	private static IRunState? _trackedRun;
	private static readonly HashSet<int> _robbedActsMemory = new();
	private static (int Act, int Col, int Row)? _freeShopCoordMemory;

	private static CurrentShopTracker? _currentShop;
	private static MerchantRoom? _pendingResumeShop;

	/// <summary>当前正在进行的商人战斗模式（None / StealCaught / DirectRob）。</summary>
	public static ShopCombatMode ActiveCombatMode { get; set; } = ShopCombatMode.None;

	/// <summary>正在执行“偷窃成功无偿购买”时暂时屏蔽 TheCourier 补货。</summary>
	public static bool SuppressRefillForSteal { get; set; }

	/// <summary>读档重进免费商店时跳过重复的地图历史写入。</summary>
	public static bool SuppressHistoryAppend { get; set; }

	/// <summary>确保内存态与当前局对齐；切局/新开局时自动清空旧局残留。</summary>
	public static void EnsureRun(IRunState? runState)
	{
		if (runState == null)
		{
			return;
		}

		if (ReferenceEquals(_trackedRun, runState))
		{
			return;
		}

		_trackedRun = runState;
		_robbedActsMemory.Clear();
		_freeShopCoordMemory = null;
		_currentShop = null;
		_pendingResumeShop = null;
		ActiveCombatMode = ShopCombatMode.None;
		SuppressRefillForSteal = false;
		SuppressHistoryAppend = false;
	}

	public static CurrentShopTracker GetOrCreateShopTracker(RunState state)
	{
		EnsureRun(state);
		int act = state.CurrentActIndex;
		MapCoord? coord = state.CurrentMapCoord;

		if (_currentShop == null || !_currentShop.Matches(act, coord))
		{
			_currentShop = new CurrentShopTracker
			{
				ActIndex = act,
				Col = coord?.col ?? -1,
				Row = coord?.row ?? -1
			};
		}

		return _currentShop;
	}

	public static void MarkActRobbedInMemory(IRunState runState, int actIndex, MapCoord? coord)
	{
		EnsureRun(runState);
		_robbedActsMemory.Add(actIndex);
		if (coord is MapCoord c)
		{
			_freeShopCoordMemory = (actIndex, c.col, c.row);
		}
	}

	public static bool IsActRobbedInMemory(IRunState runState, int actIndex)
	{
		EnsureRun(runState);
		return _robbedActsMemory.Contains(actIndex);
	}

	public static bool IsFreeShopInMemory(IRunState runState, int actIndex, MapCoord coord)
	{
		EnsureRun(runState);
		return _freeShopCoordMemory is { } saved
			&& saved.Act == actIndex
			&& saved.Col == coord.col
			&& saved.Row == coord.row;
	}

	public static void BeginDirectRobCombat(MerchantRoom shop)
	{
		_pendingResumeShop = shop;
		ActiveCombatMode = ShopCombatMode.DirectRob;
	}

	public static void BeginStealCaughtCombat()
	{
		_pendingResumeShop = null;
		ActiveCombatMode = ShopCombatMode.StealCaught;
	}

	public static bool TryConsumeDirectRobResume(MerchantRoom shop)
	{
		if (ActiveCombatMode == ShopCombatMode.DirectRob && ReferenceEquals(_pendingResumeShop, shop))
		{
			_pendingResumeShop = null;
			ActiveCombatMode = ShopCombatMode.None;
			return true;
		}

		return false;
	}

	public static void ClearCombatState()
	{
		_pendingResumeShop = null;
		ActiveCombatMode = ShopCombatMode.None;
	}
}

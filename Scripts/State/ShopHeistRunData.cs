using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;
using STS2RitsuLib.RunData;

namespace ShopHeist.State;

/// <summary>
/// 单局持久化数据（由 RitsuLib 随存档保存并在联机大厅/局内自动同步）。
/// </summary>
public sealed class ShopHeistRunStateData
{
	/// <summary>
	/// 已经“直接抢劫过商人”的层数索引列表（Act 0 / 1 / 2 ...）。
	/// 同一层内后续商店不再有商人；进入下一层后恢复正常营业。
	/// </summary>
	public List<int> RobbedActIndices { get; set; } = new();

	/// <summary>最近一次被直接抢劫的“免费商店”坐标（用于战后返回与读档恢复）。</summary>
	public int FreeShopAct { get; set; } = -1;
	public int FreeShopCol { get; set; } = -1;
	public int FreeShopRow { get; set; } = -1;
}

/// <summary>
/// 封装 RitsuLib <see cref="RunSavedData{T}"/> 的读写，记录每一层的抢劫状态与当前免费商店坐标。
/// </summary>
internal static class ShopHeistRunData
{
	private const string SlotKey = "shop_heist_run_state";

	private static RunSavedData<ShopHeistRunStateData>? _slot;

	public static void Register()
	{
		using (RitsuLibFramework.BeginModDataRegistration(Entry.ModId))
		{
			var store = RitsuLibFramework.GetRunSavedDataStore(Entry.ModId);
			_slot = store.Register(
				key: SlotKey,
				defaultFactory: static () => new ShopHeistRunStateData(),
				options: new RunSavedDataOptions
				{
					WritePolicy = RunSavedDataWritePolicy.WhenNonDefault
				});
		}

		Log.Info($"[{Entry.ModId}] 单局数据槽位已注册");
	}

	/// <summary>当前所在层（Act）是否已经被直接抢劫过。</summary>
	public static bool IsCurrentActRobbed(IRunState? runState)
	{
		if (runState is not RunState state)
		{
			return false;
		}

		if (ShopSessionState.IsActRobbedInMemory(state, state.CurrentActIndex))
		{
			return true;
		}

		var data = TryGet(state);
		return data != null && data.RobbedActIndices.Contains(state.CurrentActIndex);
	}

	/// <summary>当前地图坐标是否就是“刚抢赢的免费商店”。</summary>
	public static bool IsFreeShopHere(IRunState? runState)
	{
		if (runState is not RunState state || state.CurrentMapCoord is not MapCoord coord)
		{
			return false;
		}

		if (ShopSessionState.IsFreeShopInMemory(state, state.CurrentActIndex, coord))
		{
			return true;
		}

		var data = TryGet(state);
		if (data == null)
		{
			return false;
		}

		return data.FreeShopAct == state.CurrentActIndex
			&& data.FreeShopCol == coord.col
			&& data.FreeShopRow == coord.row;
	}

	/// <summary>标记当前层（Act）已被直接抢劫，并记录当前商店为 0 元免费商店。</summary>
	public static void MarkCurrentActRobbed(IRunState? runState)
	{
		if (runState is not RunState state)
		{
			return;
		}

		int act = state.CurrentActIndex;
		MapCoord? coord = state.CurrentMapCoord;

		// 内存镜像：客户端立即生效，不依赖主机存档回写延迟
		ShopSessionState.MarkActRobbedInMemory(state, act, coord);

		if (_slot == null)
		{
			return;
		}

		try
		{
			_slot.Modify(state, data =>
			{
				if (!data.RobbedActIndices.Contains(act))
				{
					data.RobbedActIndices.Add(act);
				}

				data.FreeShopAct = act;
				data.FreeShopCol = coord?.col ?? -1;
				data.FreeShopRow = coord?.row ?? -1;
			});

			Log.Info($"[{Entry.ModId}] 已记录第 {act + 1} 层抢劫状态（免费商店 col={coord?.col}, row={coord?.row}）");
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 写入单局数据失败: {e.Message}");
		}
	}

	private static ShopHeistRunStateData? TryGet(RunState state)
	{
		if (_slot == null)
		{
			return null;
		}

		try
		{
			return _slot.Get(state);
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 读取单局数据失败: {e.Message}");
			return null;
		}
	}
}

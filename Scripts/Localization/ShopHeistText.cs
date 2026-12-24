using System.Globalization;
using MegaCrit.Sts2.Core.Logging;
using STS2RitsuLib;
using STS2RitsuLib.Utils;

namespace ShopHeist.Localization;

/// <summary>
/// 接入 RitsuLib 原生 <see cref="I18N"/> 本地化系统（内嵌 <c>Localization/zhs.json</c>、<c>zht.json</c>、<c>eng.json</c>），
/// 自动跟随游戏语言切换且无需 .pck 文件。
/// </summary>
internal static class ShopHeistText
{
	private static I18N? _i18n;

	public static I18N? Table => _i18n;

	public static void Register()
	{
		if (_i18n != null)
		{
			return;
		}

		try
		{
			_i18n = RitsuLibFramework.CreateModLocalization(
				modId: Entry.ModId,
				instanceName: "ui",
				resourceFolders: new[] { "ShopHeist.Localization" },
				resourceAssembly: typeof(Entry).Assembly);
			Log.Info($"[{Entry.ModId}] RitsuLib 原生嵌入式本地化表已加载（zhs / zht / eng）");
		}
		catch (Exception e)
		{
			Log.Warn($"[{Entry.ModId}] 初始化 RitsuLib I18N 失败，将使用内建回退文本: {e.Message}");
		}
	}

	public static string Get(string key, string fallback)
	{
		if (_i18n == null)
		{
			return fallback;
		}

		try
		{
			return _i18n.Get(key, fallback);
		}
		catch
		{
			return fallback;
		}
	}

	private static string Format(string key, string fallbackTemplate, params object[] args)
	{
		string template = Get(key, fallbackTemplate);
		try
		{
			return string.Format(CultureInfo.InvariantCulture, template, args);
		}
		catch
		{
			return string.Format(CultureInfo.InvariantCulture, fallbackTemplate, args);
		}
	}

	public static string StealHoverTipTitle() => Get("steal.tip.title", "偷窃");

	public static string StealHoverTipBody(int chance, int fine, int failedCount, int threshold)
	{
		string riskLine = (failedCount + 1) >= threshold
			? Get("steal.tip.risk_combat", "[red]再次失手将立刻触发全队商人战斗！[/red]")
			: Format(
				"steal.tip.risk_fine",
				"首次失手罚款 [gold]{0}[/gold] 金（钱不够直接开打），本店累计失手 [gold]{1}/{2}[/gold] 次触发战斗。",
				fine, failedCount, threshold);

		return Format(
			"steal.tip.body",
			"[gold]右键[/gold]掷骰子偷取（[green]{0}%[/green] 成功率）。\n{1}\n按住 [gold]Shift + 右键[/gold] 可保留原版预览。",
			chance, riskLine);
	}

	public static string StealConfirmTitle(string itemName) =>
		Format("steal.confirm.title", "偷取【{0}】？", itemName);

	public static string StealConfirmBody(
		string itemName,
		int chance,
		int fine,
		int failedCount,
		int threshold,
		bool willTriggerCombatOnFail,
		int currentFinePool)
	{
		string failDesc = willTriggerCombatOnFail
			? Get(
				"steal.confirm.fail_combat",
				"[red]若本次失手，商人将彻底翻脸，全队立即进入战斗！[/red]\n打赢后可把罚款与该商品作为战斗奖励拿走，并直接离开本节点。")
			: Format(
				"steal.confirm.fail_fine",
				"若本次失手，你将被罚款 [gold]{0}[/gold] 金（记入本店罚款池，累计失手 [gold]{1}/{2}[/gold]）。",
				fine, failedCount + 1, threshold);

		string poolLine = currentFinePool > 0
			? Format("steal.confirm.fine_pool", "\n当前本店已被商人没收：[gold]{0}[/gold] 金。", currentFinePool)
			: string.Empty;

		return Format(
			"steal.confirm.body",
			"目标：[gold]{0}[/gold]\n当前偷窃成功率：[green]{1}%[/green]\n\n{2}{3}",
			itemName, chance, failDesc, poolLine);
	}

	public static string DiceRollingTitle() =>
		Get("dice.rolling.title", "尖塔圣物骰抛掷中…");

	public static string DiceRollingSubline(int targetChance) =>
		Format("dice.rolling.sub", "翡翠区 1~{0} 得手 · 绯红区失手", targetChance);

	public static string DiceTensLockedRolling(string tensLabel) =>
		Format("dice.rolling.tens_locked", "十位已锁定 {0} · 等待个位定生死…", tensLabel);

	public static string DiceSuccessHeadline() => Get("dice.verdict.success", "顺手牵羊，得手！");

	public static string DiceSuccessSubline(int roll, int chance, string itemName) =>
		Format("dice.verdict.success_sub", "掷出 {0} ≤ {1}，免费拿走【{2}】", roll, chance, itemName);

	public static string DiceFinedHeadline(int fine) =>
		Format("dice.verdict.fined", "失手被抓！罚款 -{0} 金", fine);

	public static string DiceFinedSubline(int roll, int chance, int failedCount, int threshold) =>
		Format("dice.verdict.fined_sub", "掷出 {0} > {1}，本店失手 {2}/{3}（打赢商人可夺回罚款）", roll, chance, failedCount, threshold);

	public static string DiceCombatEscalatedHeadline() =>
		Get("dice.verdict.combat_escalated", "商人暴怒！全队迎战！");

	public static string DiceCombatEscalatedSubline(int roll, int chance, int failedCount, int threshold, string itemName) =>
		Format("dice.verdict.combat_escalated_sub", "掷出 {0} > {1}，累计失手 {2}/{3}，战利品含罚款与【{4}】", roll, chance, failedCount, threshold, itemName);

	public static string DiceCombatBrokeHeadline() =>
		Get("dice.verdict.combat_broke", "交不起罚款！全队迎战！");

	public static string DiceCombatBrokeSubline(int roll, int chance, int fine) =>
		Format("dice.verdict.combat_broke_sub", "掷出 {0} > {1}，无力支付 {2} 金罚款，商人抄家伙了！", roll, chance, fine);

	public static string StealSuccessSelfBubble(string itemName, int roll, int chance) =>
		Format("bubble.steal.success_self", "（骰子 {0}≤{1}，得手！拿走了 {2}）……咦，刚才是不是少了一件货？", roll, chance, itemName);

	public static string StealSuccessTeammateBubble(string thiefName) =>
		Format("bubble.steal.success_teammate", "咦？{0}，你刚才手往哪儿伸呢……？算了，大概是我眼花了。", thiefName);

	public static string StealFailFinedBubble(string thiefName, int fine, int failedCount, int threshold, int roll, int chance) =>
		Format("bubble.steal.fail_fined", "抓到你了，{0}！（骰子 {1}>{2}）罚款 {3} 金！再敢动歪脑筋我就不客气了！（失手 {4}/{5}）", thiefName, roll, chance, fine, failedCount, threshold);

	public static string StealFailBrokeCombatBubble(string thiefName, int fine) =>
		Format("bubble.steal.fail_broke", "{0}，连 {1} 金罚款都交不起还敢来偷东西？！今天你们一个都别想跑！", thiefName, fine);

	public static string StealFailEscalatedCombatBubble(string thiefName, int failedCount, int threshold) =>
		Format("bubble.steal.fail_escalated", "够了！{0}，你们果然是一伙的！（失手 {1}/{2}）抄家伙吧！", thiefName, failedCount, threshold);

	public static string GetMerchantPokeWarning(int index)
	{
		int clamped = Math.Clamp(index, 0, 3);
		string fallback = clamped switch
		{
			0 => "嘿！买东西看货架，别戳我！",
			1 => "再戳一下试试？我这儿可不卖脾气！",
			2 => "你眼神不太对劲啊……想干嘛？",
			_ => "最后警告一次！再碰我，今天谁也别想好好走出这间店！"
		};
		return Get($"bubble.poke.{clamped}", fallback);
	}

	public static string RobConfirmTitle() => Get("rob.confirm.title", "抢劫商人？");

	public static string RobConfirmBody(bool isCoop, int actNumber)
	{
		string coopNote = isCoop
			? Get("rob.confirm.coop_note", "\n[gold]联机模式[/gold]：确认后将向所有队友发起投票，全员同意后同步开战。")
			: string.Empty;

		return Format(
			"rob.confirm.body",
			"确定要直接抢劫商人吗？\n\n• 获胜后返回本店，[green]所有商品变为 0 金[/green]（不补货）。\n• [red]第 {0} 层后续商店将不再有商人营业[/red]（进入下一层后恢复）。{1}",
			actNumber, coopNote);
	}

	public static string RobTeammateVoteTitle() => Get("rob.vote.title", "队友提议抢劫商人");

	public static string RobTeammateVoteBody(string proposerName, int approved, int total) =>
		Format(
			"rob.vote.body",
			"队友 [gold]{0}[/gold] 提议直接抢劫商店！（当前同意：{1}/{2}）\n\n获胜后全队各自货架 [green]0 元任拿[/green]，但[red]本层后续商店不再有商人[/red]。\n是否同意开抢？",
			proposerName, approved, total);

	public static string RobVoteWaitingBubble(int approved, int total) =>
		Format("bubble.rob.waiting", "哼，在商量什么呢？（等待队友同意抢劫：{0}/{1}）", approved, total);

	public static string RobVoteRejectedBubble(string rejectorName) =>
		Format("bubble.rob.rejected", "算你们识相！（{0} 取消了抢劫提议）", rejectorName);

	public static string RobCancelledSelfBubble() =>
		Get("bubble.rob.cancelled", "哼，我就知道你只是开玩笑的。");

	public static string RobStartCombatBubble() =>
		Get("bubble.rob.start", "想白拿我的货？先过我这一关！");

	public static string FreeShopEnteredBubble() =>
		Get("bubble.rob.free_shop", "商人已经逃走了……货架上的东西现在全归你了（0 金）。");

	public static string ActAlreadyRobbedBubble() =>
		Get("bubble.rob.act_robbed", "空荡荡的地毯上留着一张纸条：「听说有人在这层抢店，我先溜了。下层再见！——商人」");
}

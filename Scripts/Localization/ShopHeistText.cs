using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Localization;

namespace ShopHeist.Localization;

/// <summary>
/// 集中管理中英文游戏内文本与商人气泡台词，自动跟随游戏语言（简体/繁体中文 & 英文）。
/// 文案中使用原版 Godot BBCode 高亮标签（[gold]、[red]、[green]），与塔 2 原生 UI 风格一致。
/// </summary>
internal static class ShopHeistText
{
	private static readonly string[] PokeWarningsZh =
	{
		"嘿！买东西看货架，别戳我！",
		"再戳一下试试？我这儿可不卖脾气！",
		"你眼神不太对劲啊……想干嘛？",
		"最后警告一次！再碰我，今天谁也别想好好走出这间店！"
	};

	private static readonly string[] PokeWarningsEn =
	{
		"Hey! Browse the rug, stop poking me!",
		"Poke me one more time and see what happens!",
		"I don't like that look in your eyes...",
		"Last warning! Touch me again and nobody walks out peacefully!"
	};

	public static bool IsChinese()
	{
		try
		{
			object? locManager = LocManager.Instance;
			if (locManager != null)
			{
				PropertyInfo? langProp = locManager.GetType().GetProperty("Language");
				if (langProp?.GetValue(locManager) is string lang && !string.IsNullOrEmpty(lang))
				{
					return lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
				}
			}
		}
		catch
		{
			// 忽略，回退到 Godot TranslationServer
		}

		string locale = TranslationServer.GetLocale() ?? string.Empty;
		return locale.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
	}

	public static string StealHoverTipTitle() => IsChinese() ? "偷窃" : "Steal";

	public static string StealHoverTipBody(int chance, int fine, int failedCount, int threshold)
	{
		if (IsChinese())
		{
			string riskLine = (failedCount + 1) >= threshold
				? $"[red]再次失手将立刻触发全队商人战斗！[/red]"
				: $"首次失手罚款 [gold]{fine}[/gold] 金（钱不够直接开打），本店累计失手 [gold]{failedCount}/{threshold}[/gold] 次触发战斗。";

			return $"[gold]右键[/gold]掷骰子偷取（[green]{chance}%[/green] 成功率）。\n{riskLine}\n按住 [gold]Shift + 右键[/gold] 可保留原版预览。";
		}

		string enRisk = (failedCount + 1) >= threshold
			? "[red]Another failure will immediately start combat for the whole party![/red]"
			: $"First failure fines [gold]{fine}[/gold] Gold (not enough gold triggers combat). Failures here: [gold]{failedCount}/{threshold}[/gold].";

		return $"[gold]Right-click[/gold] to roll dice and steal ([green]{chance}%[/green] chance).\n{enRisk}\nHold [gold]Shift + Right-click[/gold] for vanilla preview.";
	}

	public static string StealConfirmTitle(string itemName) =>
		IsChinese() ? $"偷取【{itemName}】？" : $"Steal [{itemName}]?";

	public static string StealConfirmBody(
		string itemName,
		int chance,
		int fine,
		int failedCount,
		int threshold,
		bool willTriggerCombatOnFail,
		int currentFinePool)
	{
		if (IsChinese())
		{
			string failDesc = willTriggerCombatOnFail
				? "[red]若本次失手，商人将彻底翻脸，全队立即进入战斗！[/red]\n打赢后可把罚款与该商品作为战斗奖励拿走，并直接离开本节点。"
				: $"若本次失手，你将被罚款 [gold]{fine}[/gold] 金（记入本店罚款池，累计失手 [gold]{failedCount + 1}/{threshold}[/gold]）。";

			string poolLine = currentFinePool > 0
				? $"\n当前本店已被商人没收：[gold]{currentFinePool}[/gold] 金。"
				: string.Empty;

			return $"目标：[gold]{itemName}[/gold]\n当前偷窃成功率：[green]{chance}%[/green]\n\n{failDesc}{poolLine}";
		}

		string enFail = willTriggerCombatOnFail
			? "[red]Failing this roll will trigger Merchant combat for the whole party![/red]\nWinning grants all fined gold + this item as combat rewards, then leaves the shop."
			: $"Failing fines you [gold]{fine}[/gold] Gold (stored in the shop fine pool; strikes [gold]{failedCount + 1}/{threshold}[/gold]).";

		string enPool = currentFinePool > 0
			? $"\nGold currently confiscated here: [gold]{currentFinePool}[/gold]."
			: string.Empty;

		return $"Target: [gold]{itemName}[/gold]\nSteal Chance: [green]{chance}%[/green]\n\n{enFail}{enPool}";
	}

	public static string StealSuccessSelfBubble(string itemName, int roll, int chance) =>
		IsChinese()
			? $"（骰子 {roll}≤{chance}，顺手牵羊成功！拿走了 {itemName}）……咦，刚才是不是少了一件货？"
			: $"(Rolled {roll}≤{chance}, stole {itemName}!) ...Huh? Was something just missing from my rug?";

	public static string StealSuccessTeammateBubble(string thiefName) =>
		IsChinese()
			? $"咦？{thiefName}，你刚才手往哪儿伸呢……？算了，大概是我眼花了。"
			: $"Hey {thiefName}, what were your hands doing just now...? Must be my imagination.";

	public static string StealFailFinedBubble(string thiefName, int fine, int failedCount, int threshold, int roll, int chance) =>
		IsChinese()
			? $"抓到你了，{thiefName}！（骰子 {roll}>{chance}）罚款 {fine} 金！再敢动歪脑筋我就不客气了！（失手 {failedCount}/{threshold}）"
			: $"Caught you red-handed, {thiefName}! (Rolled {roll}>{chance}) Pay a {fine} Gold fine! Try that again and you'll regret it! ({failedCount}/{threshold})";

	public static string StealFailBrokeCombatBubble(string thiefName, int fine) =>
		IsChinese()
			? $"{thiefName}，连 {fine} 金罚款都交不起还敢来偷东西？！今天你们一个都别想跑！"
			: $"{thiefName}, can't even pay the {fine} Gold fine after stealing?! Nobody leaves in one piece!";

	public static string StealFailEscalatedCombatBubble(string thiefName, int failedCount, int threshold) =>
		IsChinese()
			? $"够了！{thiefName}，你们果然是一伙的！（失手 {failedCount}/{threshold}）抄家伙吧！"
			: $"Enough! {thiefName}, you're all in on this together! ({failedCount}/{threshold}) Let's settle this!";

	public static string GetMerchantPokeWarning(int index)
	{
		string[] lines = IsChinese() ? PokeWarningsZh : PokeWarningsEn;
		int clamped = Math.Clamp(index, 0, lines.Length - 1);
		return lines[clamped];
	}

	public static string RobConfirmTitle() => IsChinese() ? "抢劫商人？" : "Rob the Merchant?";

	public static string RobConfirmBody(bool isCoop, int actNumber)
	{
		if (IsChinese())
		{
			string coopNote = isCoop
				? "\n[gold]联机模式[/gold]：确认后将向所有队友发起投票，全员同意后同步开战。"
				: string.Empty;

			return $"确定要直接抢劫商人吗？\n\n• 获胜后返回本店，[green]所有商品变为 0 金[/green]（不补货）。\n• [red]第 {actNumber} 层后续商店将不再有商人营业[/red]（进入下一层后恢复）。{coopNote}";
		}

		string enCoop = isCoop
			? "\n[gold]Co-op Mode[/gold]: Confirming starts a party vote. Combat begins once everyone agrees."
			: string.Empty;

		return $"Rob the Merchant directly?\n\n• Victory returns you here with [green]all items at 0 Gold[/green] (no restocks).\n• [red]No merchants will appear in remaining Act {actNumber} shops[/red] (resets next Act).{enCoop}";
	}

	public static string RobTeammateVoteTitle() => IsChinese() ? "队友提议抢劫商人" : "Party Robbery Vote";

	public static string RobTeammateVoteBody(string proposerName, int approved, int total)
	{
		if (IsChinese())
		{
			return $"队友 [gold]{proposerName}[/gold] 提议直接抢劫商店！（当前同意：{approved}/{total}）\n\n获胜后全队各自货架 [green]0 元任拿[/green]，但[red]本层后续商店不再有商人[/red]。\n是否同意开抢？";
		}

		return $"[gold]{proposerName}[/gold] wants to rob the Merchant! (Agreed: {approved}/{total})\n\nVictory makes everyone's shop [green]0 Gold[/green], but [red]no merchants will appear for the rest of this Act[/red].\nJoin the heist?";
	}

	public static string RobVoteWaitingBubble(int approved, int total) =>
		IsChinese()
			? $"哼，在商量什么呢？（等待队友同意抢劫：{approved}/{total}）"
			: $"Hmph, whispering over there? (Waiting for party robbery vote: {approved}/{total})";

	public static string RobVoteRejectedBubble(string rejectorName) =>
		IsChinese()
			? $"算你们识相！（{rejectorName} 取消了抢劫提议）"
			: $"Smart choice! ({rejectorName} declined the robbery vote)";

	public static string RobCancelledSelfBubble() =>
		IsChinese()
			? "哼，我就知道你只是开玩笑的。"
			: "Hmph, I figured you were just joking.";

	public static string RobStartCombatBubble() =>
		IsChinese()
			? "想白拿我的货？先过我这一关！"
			: "Want my wares for free? Over my dead body!";

	public static string FreeShopEnteredBubble() =>
		IsChinese()
			? "商人已经逃走了……货架上的东西现在全归你了（0 金）。"
			: "The Merchant fled... Everything left on the rug is yours for 0 Gold.";

	public static string ActAlreadyRobbedBubble() =>
		IsChinese()
			? "空荡荡的地毯上留着一张纸条：「听说有人在这层抢店，我先溜了。下层再见！——商人」"
			: "A note sits on the empty rug: 'Heard someone robbed a shop in this Act. Closing early—see you next Act! - Merchant'";
}

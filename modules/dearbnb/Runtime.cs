using System;
using System.Collections.Generic;
using System.Globalization;
using Gameshaft;
using static HappyCheats.Core.DearbnbRules;

namespace HappyCheats.Dearbnb;

// Only accessed on Unity's main thread. Never retain a grant across a scene or save change.
internal sealed class Runtime
{
    private SaveLoader loader;
    private SaveData save;
    private CurrencyManager wallet;
    private QuestData quest;
    public string Session { get; private set; } = Guid.NewGuid().ToString("N");
    public bool Ready => wallet != null;

    public bool Refresh()
    {
        var current = !SceneLoader.IsLoading && SaveLoader.CurrentSaveData != null ? SaveLoader.Instance : null;
        var loaded = current != null && current.IsLoaded;
        var data = loaded ? SaveLoader.CurrentSaveData : null;
        var manager = loaded ? current.GetComponent<CurrencyManager>() : null;
        var active = loaded ? SceneLoader.ActiveQuestData : null;
        if (ReferenceEquals(current, loader) && ReferenceEquals(data, save) &&
            ReferenceEquals(manager, wallet) && ReferenceEquals(active, quest)) return false;
        loader = current;
        save = data;
        wallet = manager;
        quest = active;
        Session = Guid.NewGuid().ToString("N");
        return true;
    }

    private bool InQuest => quest != null && quest.realEstateInfo != null &&
        SceneLoader.IsInRealEstate(quest.realEstateInfo) && save?.questBudgets != null;

    // The game returns 100,000,000 when there is no next rank in its progression table.
    private bool CanAdvance(int target) => target > 0 && target < 100_000_000 && target > wallet.Prestige;

    public Dictionary<string, string> Values()
    {
        var values = new Dictionary<string, string>();
        if (Ready)
        {
            var inQuest = InQuest;
            values["Cash / 个人资金"] = wallet.Money.ToString(CultureInfo.InvariantCulture);
            if (inQuest) values["Quest budget / 任务预算"] = wallet.QuestBudget.ToString(CultureInfo.InvariantCulture);
            values["Skill points / 技能点"] = wallet.SkillPoint.ToString(CultureInfo.InvariantCulture);
            values["Rank / 等级"] = wallet.Rank.ToString(CultureInfo.InvariantCulture);
            values["available_" + Budget] = inQuest.ToString();
            values["available_" + Rank] = CanAdvance(wallet.TargetPrestige).ToString();
        }
        return values;
    }

    private static int Increase(int current, int amount)
    {
        if (current > int.MaxValue - amount) throw new InvalidOperationException("That amount would overflow the game balance. Enter less.");
        return current + amount;
    }

    private static void Apply(Action change)
    {
        // A game listener can throw after the property has already changed.
        try { change(); }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Dearbnb could not confirm the change. Check the current value before repeating. " + ex.Message, ex);
        }
    }

    public string Execute(string session, string action, int? amount)
    {
        var value = Validate(action, amount).GetValueOrDefault();
        Refresh();
        if (session != Session) throw new InvalidOperationException("Dearbnb changed scenes or saves. Check the loaded game and try again.");
        if (action == "disable_all") return "No ongoing effects. Previous grants remain.";
        if (!Ready) throw new InvalidOperationException("Load a Dearbnb game before using this action.");
        // Use the normal property notifications without reporting purchases or earned income.
        switch (action)
        {
            case Money:
                int money = Increase(wallet.Money, value);
                Apply(() => wallet.Money = money);
                return $"Main balance / 个人资金 ${wallet.Money:N0}";
            case Budget:
                if (!InQuest) throw new InvalidOperationException("Enter the active quest property to add quest budget. / 请先进入当前任务房产。");
                int budget = Increase(wallet.QuestBudget, value);
                Apply(() => wallet.QuestBudget = budget);
                return $"Quest budget / 任务预算 ${wallet.QuestBudget:N0}";
            case Skills:
                int points = Increase(wallet.SkillPoint, value);
                Apply(() => wallet.SkillPoint = points);
                return $"Skill points / 技能点 {wallet.SkillPoint}";
            case Rank:
                int target = wallet.TargetPrestige;
                if (!CanAdvance(target)) throw new InvalidOperationException("No next rank is available. / 当前无法继续升级。");
                var previous = wallet.Rank;
                Apply(() => wallet.Prestige = target);
                if (wallet.Rank != previous + 1) throw new InvalidOperationException("Check your current rank before trying again.");
                return $"Rank / 等级 {wallet.Rank}";
            default:
                throw new ArgumentException("Unknown Dearbnb action.");
        }
    }
}

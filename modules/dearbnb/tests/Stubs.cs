namespace Gameshaft;

internal sealed class CurrencyManager
{
    public Action OnMoneyChanged;
    private int money;
    public int Money
    {
        get => money;
        set { money = value; OnMoneyChanged?.Invoke(); }
    }
    public int QuestBudget { get; set; }
    public int SkillPoint { get; set; }
    public int Rank { get; private set; } = 1;
    public int TargetPrestige { get; set; } = 50;
    private int prestige;
    public int Prestige
    {
        get => prestige;
        set
        {
            prestige = value;
            if (prestige >= TargetPrestige) { Rank++; prestige -= TargetPrestige; }
        }
    }
}
internal sealed class SaveData { public object questBudgets = new(); }
internal sealed class SaveLoader
{
    public static SaveLoader Instance;
    public static SaveData CurrentSaveData;
    public bool IsLoaded;
    public CurrencyManager Wallet = new();
    public T GetComponent<T>() where T : class => Wallet as T;
}
internal sealed class QuestData { public object realEstateInfo = new(); }
internal static class SceneLoader
{
    public static bool IsLoading;
    public static QuestData ActiveQuestData;
    public static object Property;
    public static bool IsInRealEstate(object info) => info == Property;
}

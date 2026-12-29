using Gameshaft;
using HappyCheats.Dearbnb;
using System.Text.Json;
using static HappyCheats.Core.DearbnbRules;

var root = Directory.CreateTempSubdirectory("hc-dearbnb-").FullName;
try
{
    var runtime = new Runtime();
    var box = new Mailbox(root);
    const long now = 2_000_000_000;
    int checks = 0;
    void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
        checks++;
    }

    void Command(string action, object value, bool expected, string session = null, long time = now,
        string id = null, string file = null, bool duplicate = false)
    {
        id ??= Guid.NewGuid().ToString("N");
        file ??= id;
        var request = Path.Combine(root, "commands", file + ".json");
        var response = Path.Combine(root, "responses", file + ".json");
        var command = new { schema_version = 1, session_id = session ?? runtime.Session,
            request_id = id, created_utc = time, action, value };
        File.WriteAllText(request, JsonSerializer.Serialize(command));
        box.Poll(runtime, now);
        Check(!File.Exists(request), "Unconsumed request");
        if (duplicate) { Check(!File.Exists(response), "Replayed request"); return; }
        var reply = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(response));
        Check(reply.GetProperty("success").GetBoolean() == expected &&
            reply.GetProperty("request_id").GetString() == file &&
            reply.GetProperty("session_id").GetString() == runtime.Session, reply.ToString());
        if (reply.GetProperty("message").GetString().Contains("subscriber failed"))
            Check(reply.GetProperty("message").GetString().Contains("before repeating"), "Uncertain outcome needs a warning");
        File.Delete(response);
    }

    runtime.Refresh();
    Command(Money, 100, false);
    Command("disable_all", null, true);
    SaveLoader.Instance = new SaveLoader { IsLoaded = true };
    SaveLoader.CurrentSaveData = new SaveData();
    Check(runtime.Refresh() && runtime.Ready, "Game not ready");
    var wallet = SaveLoader.Instance.Wallet;
    wallet.Money = 3400;
    string first = Guid.NewGuid().ToString("N");
    Command(Money, 100000, true, id: first);
    Command(Money, 100000, false, id: first, duplicate: true);
    Command(Money, 100000, false, id: first.ToUpperInvariant(), duplicate: true);
    Command(Money, 100, false, time: now - Lifetime - 1);
    Command(Money, 100, false, time: now + 3);
    Command(Money, 100, false, file: Guid.NewGuid().ToString("N"));
    foreach (var invalid in new object[] { 0, -10, 0.5m, 1.0m, MoneyLimit + 1, null, "5", true })
        Command(Money, invalid, false);
    Command("unknown", 1, false);
    Command(Budget, 100, false);
    Command(Skills, 10, true);
    Command(Skills, SkillLimit + 1, false);
    Check(wallet.Money == 103400 && wallet.SkillPoint == 10 && wallet.QuestBudget == 0, "Grant leaked across balances or replayed");
    Check(runtime.Values()["available_" + Budget] == "False", "City budget advertised");
    wallet.Prestige = 11;
    Command(Rank, 1, false);
    Command(Rank, null, true);
    wallet.TargetPrestige = 100_000_000;
    Command(Rank, null, false);
    Check(wallet.Rank == 2 && wallet.Prestige == 0, "Rank overshot the next threshold");

    var old = runtime.Session;
    SceneLoader.ActiveQuestData = new QuestData();
    Command(Budget, 50, false, old);
    Command(Budget, 50, false); // Quest selected but not inside its property.
    SceneLoader.Property = SceneLoader.ActiveQuestData.realEstateInfo;
    SaveLoader.CurrentSaveData.questBudgets = null;
    Command(Budget, 50, false);
    SaveLoader.CurrentSaveData.questBudgets = new object();
    Command(Budget, 50, true);
    Command("disable_all", null, true);
    Check(wallet.QuestBudget == 50 && wallet.Money == 103400, "Wrong quest/money target");
    var uncertain = Guid.NewGuid().ToString("N");
    wallet.OnMoneyChanged = () => throw new InvalidOperationException("subscriber failed");
    Command(Money, 50, false, id: uncertain);
    Command(Money, 50, false, id: uncertain, duplicate: true);
    wallet.OnMoneyChanged = null;
    Check(wallet.Money == 103450, "Listener failure caused a duplicate grant");
    wallet.Money = int.MaxValue - 1;
    Command(Money, 2, false);
    Check(wallet.Money == int.MaxValue - 1, "Overflow");
    old = runtime.Session;
    SceneLoader.IsLoading = true;
    Command(Money, 1, false, old);
    Check(!runtime.Ready, "Loading is still ready");
    SceneLoader.IsLoading = false;
    SaveLoader.Instance = new SaveLoader { IsLoaded = true };
    Command(Money, 1, false, old);
    old = runtime.Session;
    SaveLoader.CurrentSaveData = new SaveData();
    Command(Money, 1, false, old);
    Check(SaveLoader.Instance.Wallet.Money == 0, "A grant crossed a save change");
    SaveLoader.Instance.IsLoaded = false;
    runtime.Refresh();
    Command(Money, 1, false);
    Check(!runtime.Ready && runtime.Values().Count == 0, "Stale wallet after unload");
    Console.WriteLine($"PASS Dearbnb runtime and mailbox ({checks} synthetic checks).");
}
finally { Directory.Delete(root, true); }

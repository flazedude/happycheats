using System.Text.Json;
using HappyCheats.Core;
using static HappyCheats.Core.RailgradeModule;

namespace HappyCheats.Tests;

internal static class RailgradeChecks
{
    private const string Session = "mission-12_345";
    private const string Request = "cb4452f1ac14439abbe5167537fcaf56";
    private const string Client = "836afdef10e94a6392fa7be9176742d1";

    public static int RunAll()
    {
        var failed = RailgradeInstallerChecks.RunAll();
        var root = Directory.CreateTempSubdirectory("hc-railgrade-module-");
        try
        {
            var module = (RailgradeModule)ModuleCatalog.Create(root.FullName).Single(m => m.Definition.Id == "railgrade");
            CheckMetadata(module);
            var status = CheckHeartbeat();
            CheckCommands(status);
            CheckDiscovery(module, root.FullName, status);
            Console.WriteLine("PASS RAILGRADE build fingerprints, metadata, heartbeat, commands and acknowledgements (offline fixtures).");
        }
        catch (Exception error) { Console.Error.WriteLine(error); failed++; }
        finally { root.Delete(recursive: true); }
        return failed;
    }

    private static void CheckMetadata(RailgradeModule module)
    {
        Check(BuildForExecutable("DAF5082850EF748C46424A2EFC553B0EB05AC85B73D44061249C514BA620A516") == "27809419" &&
            BuildForExecutable("4F97FEAE0A297D7A53D270810C13C3B878892EC2199EC988A8F3412CDD2DDCBA") == "27142092",
            "Lost or misidentified a verified RAILGRADE executable.");
        Check(BuildForExecutable(new string('F', 64)) == null && BuildForExecutable(SupportedExecutableHash[..63]) == null,
            "Accepted an unknown or truncated RAILGRADE executable hash.");
        var game = module.Definition;
        Check(game.Name == "RAILGRADE" && game.AppId == "1355090" &&
            module.GameExecutables.SequenceEqual(["Railgrade/Binaries/Win64/Railgrade-Win64-Shipping.exe"]),
            "Incorrect Steam or shared menu target.");
        var features = game.Features.ToDictionary(f => f.Id);
        Check(features["rg_freeze"].IsToggle && features["rg_rich"].IsToggle &&
            !features["rg_reset"].IsToggle && !features["rg_money"].IsToggle,
            "Only persistent effects should be restored across missions.");
        Check(features["rg_money"].ChoiceValueKey == "rg_balance" &&
            features["rg_money"].Number is { Minimum: 0, Maximum: 100_000_000, DefaultValue: 1_000_000, Step: 1 },
            "Money editor and command bounds differ.");
        var speed = features["rg_speed"];
        Check(speed.IsToggle && speed.ChoiceValueKey == "rg_multiplier" &&
            speed.Choices?.Select(x => x.Value).SequenceEqual(["2", "3", "5"]) == true,
            "The speed selector must use the trainer's multiplier values.");
    }

    private static TrainerStatus CheckHeartbeat()
    {
        var now = DateTime.UtcNow;
        var heartbeat = new
        {
            schema_version = 1, version = TrainerVersion, session_id = Session, ready = true, message = "Loaded",
            enabled = new { rg_freeze = true, rg_rich = false, rg_speed = false }, values = new { rg_multiplier = 3 },
            available = new { rg_freeze = true, rg_reset = true, rg_rich = true, rg_money = true, rg_speed = true, rg_pause = true, rg_research = true },
            last_command = Request, last_success = true, last_message = "Applied"
        };
        Snapshot Read(object data, int age = 0, int uptime = 30) =>
            Parse(JsonSerializer.SerializeToElement(data), now.AddSeconds(-age), now.AddSeconds(-uptime), now);
        var next = Read(heartbeat);
        var status = next.Status;
        Check(status.Connected && status.Ready && status.SessionId == Session && status.Message == "Loaded" &&
            status.Enabled["rg_freeze"] && !status.Enabled["rg_rich"] && status.Values["rg_multiplier"] == "3" &&
            status.Values["available_rg_money"] == bool.TrueString, "Lost confirmed state or availability.");
        Check(Read(heartbeat with { ready = false }).Status is { Connected: true, Ready: false },
            "A loading mission should keep its connection.");
        Check(Read(heartbeat, age: -2).Status.Connected && !Read(heartbeat, age: -3).Status.Connected,
            "Allow exactly the exFAT timestamp rounding interval.");
        Check(!Read(heartbeat, age: 7).Status.Connected && !Read(heartbeat, age: -30).Status.Connected &&
            !Read(heartbeat, age: 2, uptime: 1).Status.Connected, "Accepted a stale, future or pre-launch heartbeat.");
        Check(!Read(heartbeat with { schema_version = 2 }).Status.Connected &&
            !Read(heartbeat with { version = "unknown" }).Status.Connected &&
            !Read(heartbeat with { session_id = "bad\nsession" }).Status.Connected, "Accepted an incompatible heartbeat.");

        Check(Acknowledged(next, Session, Request), "Missed a successful acknowledgement.");
        Check(!Acknowledged(Read(heartbeat, age: 7), Session, Request), "A stale report acknowledged a command.");
        Reject<IOException>(() => Acknowledged(next, "new-mission", Request));
        var failure = Read(heartbeat with { last_success = false, last_message = "No mission balance." });
        Check(!Acknowledged(failure, Session, Client), "An unrelated command was treated as ours.");
        var error = Reject<InvalidOperationException>(() => Acknowledged(failure, Session, Request));
        Check(error.Message == "No mission balance.", "The game's failure reason was lost.");
        return status;
    }

    private static void CheckCommands(TrainerStatus status)
    {
        string Command(string id, bool? enabled = null, int? value = null, TrainerStatus? current = null) =>
            Format(current ?? status, status, id, enabled, value, Request, Client, 1700000000);
        const string header = $"schema_version=1\nsession_id={Session}\nrequest_id={Request}\nclient={Client}\ncreated_utc=1700000000\n";
        var loading = status with { Ready = false, Values = new Dictionary<string, string>() };
        foreach (var id in new[] { "rg_freeze", "rg_rich", "rg_speed", "rg_pause" })
        {
            Check(Command(id, true) == header + $"action={id}\nenabled=1\n", $"Invalid {id} toggle.");
            Check(Command(id, false, current: loading) == header + $"action={id}\nenabled=0\n", $"Cannot turn off {id} during loading.");
            Reject<InvalidOperationException>(() => Command(id, true, current: loading));
            Reject<ArgumentException>(() => Command(id));
            Reject<ArgumentException>(() => Command(id, true, 1));
        }
        Check(Command("disable_all", current: loading) == header + "action=disable_all\n", "Cannot cancel toggles during loading.");
        Check(Command("rg_reset") == header + "action=rg_reset\n", "Timer reset must be a single valueless command.");
        Check(Command("rg_research") == header + "action=rg_research\n", "Research must run only once.");
        foreach (var amount in new[] { 0, 1_000_000, 100_000_000 })
            Check(Command("rg_money", value: amount) == header + $"action=rg_money\nvalue={amount}\n", "Invalid integer money command.");
        foreach (var speed in new[] { 2, 3, 5 })
            Check(Command("rg_multiplier", value: speed) == header + $"action=rg_multiplier\nvalue={speed}\n", "Invalid speed command.");
        foreach (var amount in new int?[] { null, -1, 100_000_001 }) Reject<ArgumentException>(() => Command("rg_money", value: amount));
        Reject<ArgumentException>(() => Command("rg_money", true, 1));
        Reject<ArgumentException>(() => Command("rg_multiplier", value: 4));
        Reject<ArgumentException>(() => Command("rg_reset", false));
        Reject<ArgumentException>(() => Command("disable_all", value: 0));
        Reject<ArgumentException>(() => Command("unknown"));
        Reject<InvalidOperationException>(() => Command("rg_reset", current: status with { Connected = false }));
        Reject<InvalidOperationException>(() => Command("rg_money", value: 1, current: status with { SessionId = "another-mission" }));
        var limited = status with { Values = new Dictionary<string, string>
            { ["available_rg_speed"] = "false", ["available_rg_money"] = "true" } };
        Reject<InvalidOperationException>(() => Command("rg_multiplier", value: 2, current: limited));
        Reject<InvalidOperationException>(() => Command("rg_freeze", true, current: limited));
        Check(Command("rg_money", value: 1, current: limited) == header + "action=rg_money\nvalue=1\n",
            "Missing time controls blocked the active money target.");
    }

    private static void CheckDiscovery(RailgradeModule module, string root, TrainerStatus status)
    {
        var apps = Path.Combine(root, "steamapps");
        var game = Directory.CreateDirectory(Path.Combine(apps, "common", "Railgrade")).FullName;
        GameInstallation Discover() => module.DiscoverAsync(game).GetAwaiter().GetResult();
        Check(!Discover().IsInstalled, "Discovered a missing executable.");
        File.WriteAllText(Path.Combine(apps, "appmanifest_1355090.acf"), $"\"buildid\" \"{SupportedSteamBuild}\"");
        var file = Path.Combine(game, Executable);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "unsupported fixture");
        var found = Discover();
        Check(found is { IsInstalled: true, Compatible: false, TrainerInstalled: false } && found.Build == SupportedSteamBuild &&
            found.Message.Contains(SupportedSteamBuild), "The Steam build label alone must not establish compatibility.");
        var stale = found with { Compatible = true, TrainerInstalled = true };
        Reject<IOException>(() => module.InstallAsync(stale).GetAwaiter().GetResult());
        Check(!module.ReadStatusAsync(stale).GetAwaiter().GetResult().Connected, "Connected to an unsupported executable.");
        Reject<IOException>(() => module.SendAsync(stale, status, "rg_freeze", true).GetAwaiter().GetResult());
        Reject<IOException>(() => module.SetValueAsync(stale, status, "rg_money", 100).GetAwaiter().GetResult());
        Reject<ArgumentException>(() => module.SetValueAsync(stale, status, "rg_money", 1.5m).GetAwaiter().GetResult());
        Reject<ArgumentException>(() => module.SelectAsync(stale, status, "rg_speed", "2.0").GetAwaiter().GetResult());
        Check(Directory.GetFiles(game, "*", SearchOption.AllDirectories).Length == 1 && File.ReadAllText(file) == "unsupported fixture",
            "A rejected operation wrote files in the fixture.");
    }

    private static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
    }

    private static T Reject<T>(Action operation) where T : Exception
    {
        try { operation(); }
        catch (T error) { return error; }
        throw new Exception($"Expected RAILGRADE to reject the operation with {typeof(T).Name}.");
    }
}

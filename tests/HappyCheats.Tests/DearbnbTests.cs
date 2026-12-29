using System.Text.Json;
using HappyCheats.Core;
using static HappyCheats.Core.DearbnbRules;

namespace HappyCheats.Tests;

internal static class DearbnbTests
{
    public static int RunAll()
    {
        var root = Path.Combine(Path.GetTempPath(), "hc-dearbnb-module-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var module = (DearbnbModule)ModuleCatalog.Create(root).Single(m => m.Definition.Id == "dearbnb");
            var definition = module.Definition;
            Check(definition.Name == "Dearbnb" && definition.AppId == "4338180" &&
                module.GameExecutables.SequenceEqual(["Dearbnb.exe"]), "Incorrect Steam or executable routing.");
            Check(module is IFeatureValueModule &&
                definition.Features.Select(f => f.Id).SequenceEqual([Money, Budget, Skills, Rank]),
                "Expected three numeric grants followed by one rank action.");
            Check(definition.Features.All(f => !f.IsToggle && f.Choices == null &&
                f.Name.Contains(" / ") && f.Description.Contains(" / ") && f.Group.Contains(" / ")),
                "Each grant must be a bilingual one-shot action.");
            Check(definition.Features.Select(f => f.Number).SequenceEqual(new FeatureNumber?[]
            {
                new(1, 10_000_000, 100_000, Unit: "$"), new(1, 1_000_000, 10_000, Unit: "$"),
                new(1, 1_000, 10), null
            }), "Incorrect numeric limits or defaults.");

            var status = CheckStatus();
            CheckCommands(definition, status);
            CheckUnsupportedBuild(module, root, status);
            Console.WriteLine("PASS Dearbnb module metadata, discovery, status and one-shot commands (offline fixtures).");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { Directory.Delete(root, true); }
    }

    private static TrainerStatus CheckStatus()
    {
        var session = Guid.NewGuid().ToString("N");
        var last = Guid.NewGuid().ToString("N");
        var heartbeat = new
        {
            schema_version = 1, process_id = 103, session_id = session, plugin_version = DearbnbModule.TrainerVersion,
            bindings_valid = true, assembly_sha256 = DearbnbModule.SupportedAssemblyHash.ToUpperInvariant(),
            ready = true, message = "Loaded", values = new { money = 1234 }, last_command = last
        };
        TrainerStatus Parse(object json, int pid = 103) =>
            DearbnbModule.ParseStatus(JsonSerializer.SerializeToElement(json), pid);
        var status = Parse(heartbeat);
        Check(status.Connected && status.Ready && status.SessionId == session && status.LastCommand == last &&
            status.Message == "Loaded" && status.Enabled.Count == 0 && status.Values["money"] == "1234",
            "Valid heartbeat did not preserve the live session or balance.");
        Check(Parse(heartbeat with { ready = false }) is { Connected: true, Ready: false },
            "Loading must be distinct from losing the connection.");
        Check(!Parse(heartbeat, 104).Connected, "Accepted another process's heartbeat.");
        Check(!Parse(heartbeat with { schema_version = 2 }).Connected, "Accepted a different protocol version.");
        Check(!Parse(heartbeat with { plugin_version = "0.0.0" }).Connected, "Accepted an incompatible plugin.");
        Check(!Parse(heartbeat with { bindings_valid = false }).Connected, "Accepted invalid bindings.");
        Check(!Parse(heartbeat with { session_id = "invalid" }).Connected, "Accepted an invalid session.");
        Check(!Parse(heartbeat with { assembly_sha256 = new string('0', 64) }).Connected, "Accepted an unknown build.");
        return status;
    }

    private static void CheckCommands(GameDefinition definition, TrainerStatus status)
    {
        var request = Guid.NewGuid().ToString("N");
        JsonElement Command(string action, decimal? amount = null, bool? toggle = null, TrainerStatus? fresh = null) =>
            JsonSerializer.SerializeToElement(DearbnbModule.CreateCommand(status, fresh ?? status, request, action, toggle, amount));
        var loading = status with { Ready = false };
        var replaced = status with { SessionId = Guid.NewGuid().ToString("N") };
        foreach (var feature in definition.Features)
        {
            var id = feature.Id;
            var amount = feature.Number?.DefaultValue;
            Reject<ArgumentException>(() => Command(id, amount, false));
            Reject<ArgumentException>(() => Command(id, amount, true));
            Reject<InvalidOperationException>(() => Command(id, amount, fresh: loading));
            Reject<InvalidOperationException>(() => Command(id, amount, fresh: replaced));
            Reject<InvalidOperationException>(() => Command(id, amount, fresh: status with { Connected = false }));
            var before = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var json = Command(id, amount);
            var stamp = json.GetProperty("created_utc").GetInt64();
            Check(json.GetProperty("schema_version").GetInt32() == 1 &&
                json.GetProperty("session_id").GetString() == status.SessionId &&
                json.GetProperty("request_id").GetString() == request && json.GetProperty("action").GetString() == id &&
                stamp >= before && stamp <= DateTimeOffset.UtcNow.ToUnixTimeSeconds(), "Incorrect command routing or timestamp.");
            if (feature.Number is not { } number)
            {
                Check(json.GetProperty("value").ValueKind == JsonValueKind.Null, "Rank must use a valueless action.");
                Reject<ArgumentException>(() => Command(id, 1));
                continue;
            }
            foreach (var value in new[] { number.Minimum, number.DefaultValue, number.Maximum, 5.00m })
            {
                var token = Command(id, value).GetProperty("value");
                Check(token.ValueKind == JsonValueKind.Number && token.TryGetInt32(out var parsed) && parsed == value,
                    $"Expected an integer wire value for {id}.");
            }
            foreach (var invalid in new decimal?[] { null, -1, 0, 1.5m, number.Maximum + 1, decimal.MaxValue })
                Reject<ArgumentException>(() => Command(id, invalid));
        }
        Reject<ArgumentException>(() => Command("unknown"));
        Reject<ArgumentException>(() => Command("disable_all", 1));
        Reject<ArgumentException>(() => Command("disable_all", toggle: false));
        Reject<InvalidOperationException>(() => Command("disable_all", fresh: replaced));
        var disable = Command("disable_all", fresh: loading);
        Check(disable.GetProperty("action").GetString() == "disable_all" &&
            disable.GetProperty("value").ValueKind == JsonValueKind.Null, "Disable all must work during loading.");
    }

    private static void CheckUnsupportedBuild(DearbnbModule module, string root, TrainerStatus status)
    {
        var folder = Path.Combine(root, "steamapps", "common", "Dearbnb");
        Directory.CreateDirectory(folder);
        GameInstallation Discover() => module.DiscoverAsync(folder).GetAwaiter().GetResult();
        Check(!Discover().IsInstalled, "A missing executable should fail discovery.");
        File.WriteAllText(Path.Combine(folder, "Dearbnb.exe"), "synthetic executable marker");
        Check(Discover() is { IsInstalled: true, Compatible: false }, "Missing gameplay assembly was accepted.");
        var assembly = Path.Combine(folder, "Dearbnb_Data", "Managed", "Gameshaft.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(assembly)!);
        File.WriteAllText(assembly, "synthetic unsupported assembly");
        var unsupported = Discover();
        Check(unsupported is { IsInstalled: true, Compatible: false, TrainerInstalled: false } &&
            unsupported.Message.Contains(DearbnbModule.SteamBuild), "Unknown build needs an actionable error.");
        var stale = unsupported with { Compatible = true, TrainerInstalled = true };
        Reject<IOException>(() => module.InstallAsync(stale).GetAwaiter().GetResult());
        Check(!module.ReadStatusAsync(stale).GetAwaiter().GetResult().Connected, "Connected to a synthetic directory.");
        Reject<InvalidOperationException>(() => module.SetValueAsync(stale, status, Money, 100).GetAwaiter().GetResult());
        Reject<InvalidOperationException>(() => module.SendAsync(stale, status, Rank).GetAwaiter().GetResult());
        Reject<ArgumentException>(() => module.SendAsync(stale, status, Money).GetAwaiter().GetResult());
        Reject<ArgumentException>(() => module.SetValueAsync(stale, status, Rank, 1).GetAwaiter().GetResult());
        Check(!Directory.Exists(Path.Combine(folder, "BepInEx")), "Rejected operation wrote trainer or command files.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected Dearbnb to reject the operation with {typeof(T).Name}.");
    }
}

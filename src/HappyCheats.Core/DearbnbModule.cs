using System.Text.Json;
using static HappyCheats.Core.ModuleIO;
using static HappyCheats.Core.DearbnbRules;

namespace HappyCheats.Core;

public sealed class DearbnbModule(string baseDirectory) : IGameModule, IFeatureValueModule
{
    public const string TrainerVersion = DearbnbRules.Version;
    public const string SupportedAssemblyHash = Sha256;
    public const string SteamBuild = "27476004";
    private const string Exe = "Dearbnb.exe";
    private const string Mailbox = "BepInEx/HappyCheats/dearbnb/";
    private readonly string package = Path.Combine(baseDirectory, "payload", "dearbnb");
    private readonly SemaphoreSlim operations = new(1, 1);

    public IReadOnlyList<string> GameExecutables { get; } = [Exe];
    public GameDefinition Definition { get; } = new("dearbnb", "Dearbnb", $"Steam build {SteamBuild}", "4338180", "DB",
        "One-time grants for the loaded game. Autosaves can keep changes. / 单次增加资金与技能点或提升等级，自动存档会保留更改。",
        [
            new(Money, "Add money / 增加金钱", "Add to your main balance once. Quest funds are separate. / 单次增加个人资金，任务预算另计。",
                "", Group: "Funds / 资金", Number: new(1, MoneyLimit, 100_000, Unit: "$")),
            new(Budget, "Add quest budget / 增加任务预算", "Enter the active quest property first. Only its budget changes. / 进入当前任务房产后，仅增加该任务的预算。",
                "", Group: "Funds / 资金", Number: new(1, BudgetLimit, 10_000, Unit: "$")),
            new(Skills, "Add skill points / 增加技能点", "Grant unspent points to use in the skill tree. / 增加可分配的技能点。",
                "", Group: "Progression / 成长", Number: new(1, SkillLimit, 10)),
            new(Rank, "Next rank / 提升一级", "Fill prestige to the next rank once. This can trigger unlocks and cannot be undone by Disable all. / 补足声望提升一级，可能触发解锁，全部关闭无法撤销。",
                "", Group: "Progression / 成长")
        ]);

    private static bool Supported(string root) => File.Exists(SafePath(root, Exe))
        && string.Equals(Hash(SafePath(root, DearbnbRules.Assembly)), SupportedAssemblyHash, StringComparison.OrdinalIgnoreCase);

    public Task<GameInstallation> DiscoverAsync(string? directory = null) => Task.Run(() =>
    {
        try
        {
            var (root, build) = FindSteam(Definition.AppId, Exe, directory);
            var running = Processes(root, Exe).Length != 0;
            try
            {
                if (!Supported(root)) return new GameInstallation(root, build, true, false, running, false,
                    $"Unsupported Dearbnb files. This trainer targets Steam build {SteamBuild}. Check Library Update.");
                var installed = DearbnbInstaller.Installed(root);
                var verified = installed && DearbnbInstaller.MatchesInstalledPackage(package, root);
                return new GameInstallation(root, build, true, verified, running, true,
                    verified ? "Trainer installed · ready to launch" : installed ? "Close Dearbnb and use Install / update to verify the trainer."
                    : "Compatible Steam build · ready to install");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return new GameInstallation(root, build, true, false, running, false, "Check Dearbnb and its trainer files. " + ex.Message);
            }
        }
        catch (Exception ex) { return new GameInstallation(directory ?? "", "", false, false, false, false, ex.Message); }
    });

    private static void CheckClosed(string root)
    {
        if (Processes(root, Exe).Length != 0) throw new IOException("Close Dearbnb before changing trainer files.");
    }

    private async Task Exclusive(Func<Task> operation)
    {
        if (!await operations.WaitAsync(0)) throw new InvalidOperationException("Another Dearbnb operation is in progress. Wait for it to finish.");
        try { await Task.Run(operation); }
        finally { operations.Release(); }
    }

    public Task InstallAsync(GameInstallation installation, IProgress<string>? progress = null) => Exclusive(() =>
    {
        var root = installation.Directory;
        if (!Supported(root)) throw new IOException($"Unsupported Dearbnb build. Expected Steam build {SteamBuild}.");
        DearbnbInstaller.Install(package, root, () => CheckClosed(root), progress);
        if (!DearbnbInstaller.MatchesInstalledPackage(package, root)) throw new IOException("Dearbnb trainer installation did not verify. Retry Install / update.");
        return Task.CompletedTask;
    });

    public Task RemoveAsync(GameInstallation installation, IProgress<string>? progress = null) => Exclusive(() =>
    {
        DearbnbInstaller.Remove(installation.Directory, () => CheckClosed(installation.Directory), progress);
        return Task.CompletedTask;
    });

    public Task LaunchAsync(GameInstallation installation)
    {
        var (root, _) = FindSteam(Definition.AppId, Exe);
        if (!Path.TrimEndingDirectorySeparator(Path.GetFullPath(installation.Directory)).Equals(
            Path.TrimEndingDirectorySeparator(root), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Scan Steam again to select the registered Dearbnb folder.");
        return LaunchSteam(Definition.AppId);
    }

    internal static TrainerStatus ParseStatus(JsonElement json, int pid)
    {
        var session = Text(json, "session_id");
        var process = Object(json, "process_id");
        if (Text(json, "schema_version") != "1" || process.ValueKind != JsonValueKind.Number
            || !process.TryGetInt32(out var reportedPid) || reportedPid != pid
            || !Guid.TryParseExact(session, "N", out _) || Text(json, "plugin_version") != TrainerVersion
            || !Bool(json, "bindings_valid") || !Text(json, "assembly_sha256").Equals(SupportedAssemblyHash, StringComparison.OrdinalIgnoreCase))
            return TrainerStatus.Offline("Dearbnb build or trainer mismatch. Close the game and check Library Update.");
        return new TrainerStatus(true, Bool(json, "ready"), Text(json, "message"), session,
            new Dictionary<string, bool>(), Strings(Object(json, "values")), Text(json, "last_command"));
    }

    public Task<TrainerStatus> ReadStatusAsync(GameInstallation installation) => Task.Run(() =>
    {
        if (!installation.IsInstalled) return TrainerStatus.Offline(installation.Message);
        var processes = Processes(installation.Directory, Exe);
        if (processes.Length == 0) return TrainerStatus.Offline();
        if (processes.Length != 1) return TrainerStatus.Offline("Keep only one Dearbnb instance running.");
        try
        {
            var path = SafePath(installation.Directory, Mailbox + "status.json");
            var modified = File.GetLastWriteTimeUtc(path);
            if (modified < processes[0].Started || Math.Abs((DateTime.UtcNow - modified).TotalSeconds) > 6)
                return TrainerStatus.Offline("Waiting for Dearbnb. Resume the game or close it and use Install / update.");
            return ParseStatus(ReadJson(path), processes[0].Id);
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return TrainerStatus.Offline("Waiting for Dearbnb trainer status. " + ex.Message);
        }
    });

    public Task SendAsync(GameInstallation installation, TrainerStatus status, string featureId, bool? enabled = null) =>
        Dispatch(installation, status, featureId, enabled, null);

    public Task SetValueAsync(GameInstallation installation, TrainerStatus status, string featureId, decimal value) =>
        Dispatch(installation, status, featureId, null, value);

    internal static object CreateCommand(TrainerStatus requested, TrainerStatus fresh, string id, string action, bool? enabled, decimal? amount)
    {
        if (enabled.HasValue) throw new ArgumentException("Dearbnb actions do not accept toggle states.");
        var value = Validate(action, amount);
        if (!fresh.Connected) throw new InvalidOperationException(fresh.Message);
        if (requested.SessionId != fresh.SessionId || !Guid.TryParseExact(fresh.SessionId, "N", out _))
            throw new InvalidOperationException("The loaded game changed. Check the current balance and try again.");
        if (action != "disable_all" && !fresh.Ready) throw new InvalidOperationException("Load a Dearbnb game first.");
        return new { schema_version = 1, session_id = fresh.SessionId, request_id = id, action, value,
            created_utc = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
    }

    private Task Dispatch(GameInstallation installation, TrainerStatus status, string action, bool? enabled, decimal? amount) => Exclusive(async () =>
    {
        var root = installation.Directory;
        var fresh = await ReadStatusAsync(installation);
        var id = Guid.NewGuid().ToString("N");
        var command = CreateCommand(status, fresh, id, action, enabled, amount);
        if (!Supported(root) || !DearbnbInstaller.MatchesInstalledPackage(package, root))
            throw new IOException("Dearbnb or its trainer changed. Close the game and use Install / update.");
        var request = SafePath(root, Mailbox + "commands/" + id + ".json");
        var response = SafePath(root, Mailbox + "responses/" + id + ".json");
        try
        {
            WriteJson(request, command);
            for (int i = 0; i < Lifetime * 5; i++)
            {
                await Task.Delay(200);
                if (!File.Exists(response)) continue;
                var result = ReadJson(response);
                if (Text(result, "schema_version") != "1" || Text(result, "session_id") != fresh.SessionId || Text(result, "request_id") != id)
                    throw new IOException("Dearbnb session changed. Check your balance before repeating this action.");
                File.Delete(response);
                if (!Bool(result, "success")) throw new InvalidOperationException(Text(result, "message", "Dearbnb rejected this action."));
                return;
            }
            throw new TimeoutException("No reply from Dearbnb. Resume gameplay and check the current value before repeating this action.");
        }
        finally
        {
            try { File.Delete(request); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    });
}

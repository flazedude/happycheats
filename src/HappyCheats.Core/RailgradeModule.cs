using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using static HappyCheats.Core.ModuleIO;

namespace HappyCheats.Core;

public sealed class RailgradeModule(string baseDirectory) : IGameModule, IFeatureValueModule, IFeatureChoiceModule
{
    public const string Executable = "Railgrade/Binaries/Win64/Railgrade-Win64-Shipping.exe";
    public const string SupportedSteamBuild = "27809419";
    public const string SupportedExecutableHash = "DAF5082850EF748C46424A2EFC553B0EB05AC85B73D44061249C514BA620A516";
    internal const string PreviousSteamBuild = "27142092";
    internal const string PreviousExecutableHash = "4F97FEAE0A297D7A53D270810C13C3B878892EC2199EC988A8F3412CDD2DDCBA";
    internal static string? BuildForExecutable(string hash) => hash.ToUpperInvariant() switch
    {
        SupportedExecutableHash => SupportedSteamBuild,
        PreviousExecutableHash => PreviousSteamBuild,
        _ => null
    };

    public const string TrainerVersion = "1.0.0";
    private const string Bridge = "Railgrade/Binaries/Win64/ue4ss/Mods/HappyCheatsRailgrade/bridge/";
    private const string TimeGroup = "Time / 时间";
    private const string MoneyGroup = "Funds / 资金";
    private readonly string package = Path.Combine(baseDirectory, "payload", "railgrade");
    private readonly SemaphoreSlim operations = new(1, 1);
    private readonly object gate = new();
    private (string Path, long Size, DateTime Modified, bool Matches)? inspected;

    public IReadOnlyList<string> GameExecutables { get; } = [Executable];
    public GameDefinition Definition { get; } = new("railgrade", "RAILGRADE", $"Steam {SupportedSteamBuild} / {PreviousSteamBuild}", "1355090", "RG",
        "Experimental single-player controls. Load a mission first. / 实验性单人修改器，请先进入关卡。",
        [
            new("rg_freeze", "Freeze mission timer / 暂停计时", "Hold the mission clock while trains and factories run. / 仅暂停任务计时，列车和工厂继续运行。", "", true, TimeGroup),
            new("rg_reset", "Reset mission timer / 重置计时", "Reset elapsed mission time once. / 将本关已用时间清零一次。", "", false, TimeGroup),
            new("rg_speed", "Game speed / 游戏加速", "Choose a multiplier, then switch it on. / 选择倍率后开启加速。", "", true, TimeGroup,
                [new("2", "2×"), new("3", "3×"), new("5", "5×")], "rg_multiplier"),
            new("rg_pause", "Pause simulation / 暂停模拟", "Stop trains and production with the game's pause control. Switch off to resume. / 暂停列车和生产，关闭后恢复。", "", true, TimeGroup),
            new("rg_money", "Set money / 设置资金", "Set the current mission balance once. Autosaves can retain it. / 单次设置当前关卡资金，自动存档可能保留更改。", "", false, MoneyGroup,
                ChoiceValueKey: "rg_balance", Number: new(0, 100_000_000, 1_000_000)),
            new("rg_rich", "Unlimited money / 无限资金", "Keep at least 1,000,000 in the current mission. Turning off stops refills. / 关卡资金低于一百万时自动补足。", "", true, MoneyGroup),
            new("rg_research", "Finish research / 完成研究", "Finish the selected project once. Choose a research topic first. / 请先选择研究项目，再单次完成该项目。", "", false, "Research / 研究")
        ]);

    private bool Supported(string root, bool force = false)
    {
        var file = new FileInfo(SafePath(root, Executable));
        if (!file.Exists) return false;
        lock (gate)
        {
            if (!force && inspected is { } last && file.FullName == last.Path && file.Length == last.Size && file.LastWriteTimeUtc == last.Modified)
                return last.Matches;
            var matches = BuildForExecutable(Hash(file.FullName)) != null;
            inspected = (file.FullName, file.Length, file.LastWriteTimeUtc, matches);
            return matches;
        }
    }

    public Task<GameInstallation> DiscoverAsync(string? directory = null) => Task.Run(() =>
    {
        try
        {
            var (root, build) = FindSteam(Definition.AppId, Executable, directory);
            var running = Processes(root, Executable).Length != 0;
            var installed = RailgradeInstaller.Installed(root);
            if (!Supported(root)) return new GameInstallation(root, build, true, installed, running, false,
                $"Unsupported RAILGRADE build. Check Library Update for a trainer newer than Steam build {SupportedSteamBuild}.");
            var message = "RAILGRADE detected. Install the trainer with the game closed.";
            if (installed)
            {
                try
                {
                    message = RailgradeInstaller.MatchesPackage(package, root)
                        ? "RAILGRADE trainer installed. Load a mission to use the controls."
                        : "RAILGRADE trainer update required. Close the game and use Install / update.";
                }
                catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
                { message = "RAILGRADE trainer update required. " + e.Message; }
            }
            return new GameInstallation(root, build, true, installed, running, true, message);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        { return new GameInstallation(directory ?? "", "", false, false, false, false, e.Message); }
    });

    private async Task Exclusive(Action operation)
    {
        if (!await operations.WaitAsync(0)) throw new InvalidOperationException("RAILGRADE is busy. Wait for the current operation to finish.");
        try { await Task.Run(operation); }
        finally { operations.Release(); }
    }

    public Task InstallAsync(GameInstallation installation, IProgress<string>? progress = null) => Exclusive(() =>
    {
        var root = installation.Directory;
        progress?.Report("Checking RAILGRADE and trainer files…");
        if (!installation.IsInstalled || !Supported(root, true)) throw new IOException("Unsupported RAILGRADE executable. Check Library Update.");
        RailgradeInstaller.Install(package, root);
        if (!RailgradeInstaller.MatchesPackage(package, root)) throw new IOException("RAILGRADE verification failed. Retry Install / update.");
        progress?.Report("RAILGRADE trainer verified.");
    });

    public Task RemoveAsync(GameInstallation installation, IProgress<string>? progress = null) => Exclusive(() =>
    {
        if (!installation.IsInstalled) throw new IOException("Select the RAILGRADE installation first.");
        RailgradeInstaller.Remove(installation.Directory);
        progress?.Report("RAILGRADE trainer removed.");
    });

    public Task LaunchAsync(GameInstallation installation)
    {
        var (root, _) = FindSteam(Definition.AppId, Executable);
        if (!installation.IsInstalled || !Path.GetFullPath(installation.Directory).Equals(root, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Use Find in Steam to select the registered RAILGRADE folder.");
        return LaunchSteam(Definition.AppId);
    }

    internal sealed record Snapshot(TrainerStatus Status, bool Success = false, string Result = "");

    internal static Snapshot Parse(JsonElement json, DateTime modified, DateTime started, DateTime now)
    {
        var session = Text(json, "session_id");
        // An exFAT Steam library can round a fresh status up to two seconds ahead.
        if (modified < started || modified < now.AddSeconds(-6) || modified > now.AddSeconds(2)
            || Text(json, "version") != TrainerVersion || Text(json, "schema_version") != "1"
            || !Regex.IsMatch(session, @"\A[a-zA-Z0-9_-]{8,96}\z"))
            return new(TrainerStatus.Offline("Waiting for a fresh RAILGRADE session. Restart the game after installation."));
        var values = Strings(Object(json, "values"));
        foreach (var (key, available) in Bools(Object(json, "available"))) values["available_" + key] = available.ToString();
        return new(new TrainerStatus(true, Bool(json, "ready"), Text(json, "message"), session, Bools(Object(json, "enabled")),
            values, Text(json, "last_command")), Bool(json, "last_success"), Text(json, "last_message"));
    }

    private Snapshot Read(GameInstallation installation)
    {
        try
        {
            var root = installation.Directory;
            if (!installation.IsInstalled || !installation.TrainerInstalled) return new(TrainerStatus.Offline(installation.Message));
            if (!Supported(root)) return new(TrainerStatus.Offline("Unsupported RAILGRADE build. Check Library Update."));
            var processes = Processes(root, Executable);
            if (processes.Length != 1) return new(TrainerStatus.Offline("Launch one copy of RAILGRADE from the selected folder."));
            var file = new FileInfo(SafePath(root, Bridge + "status.json"));
            if (file.Exists && file.Length is > 0 and <= 16384)
                return Parse(ReadJson(file.FullName), file.LastWriteTimeUtc, processes[0].Started, DateTime.UtcNow);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { }
        return new(TrainerStatus.Offline("Waiting for the RAILGRADE trainer. Restart the game after installation."));
    }

    public Task<TrainerStatus> ReadStatusAsync(GameInstallation installation) => Task.Run(() => Read(installation).Status);

    public Task SendAsync(GameInstallation installation, TrainerStatus status, string featureId, bool? enabled = null) =>
        Send(installation, status, featureId, enabled, null);

    public Task SetValueAsync(GameInstallation installation, TrainerStatus status, string featureId, decimal value) =>
        featureId == "rg_money" && value == decimal.Truncate(value) && value is >= 0 and <= 100_000_000
            ? Send(installation, status, featureId, null, (int)value)
            : throw new ArgumentException("Enter a whole money amount from 0 to 100,000,000.");

    public Task SelectAsync(GameInstallation installation, TrainerStatus status, string featureId, string choice) =>
        featureId == "rg_speed" && choice is "2" or "3" or "5"
            ? Send(installation, status, "rg_multiplier", null, int.Parse(choice, CultureInfo.InvariantCulture))
            : throw new ArgumentException("Select 2×, 3× or 5× game speed.");

    internal static string Format(TrainerStatus current, TrainerStatus requested, string action, bool? enabled, int? value,
        string request, string client, long created)
    {
        if (!current.Connected) throw new InvalidOperationException(current.Message);
        if (current.SessionId != requested.SessionId) throw new InvalidOperationException("RAILGRADE mission changed. Retry in the current mission.");
        var valid = action switch
        {
            "rg_freeze" or "rg_pause" or "rg_speed" or "rg_rich" => enabled.HasValue && value == null,
            "rg_money" => enabled == null && value is >= 0 and <= 100_000_000,
            "rg_multiplier" => enabled == null && value is 2 or 3 or 5,
            "rg_reset" or "rg_research" or "disable_all" => enabled == null && value == null,
            _ => false
        };
        if (!valid) throw new ArgumentException("Invalid RAILGRADE command.");
        if (enabled != false && action != "disable_all")
        {
            if (!current.Ready) throw new InvalidOperationException(current.Message);
            var target = action == "rg_multiplier" ? "rg_speed" : action;
            if (!bool.TryParse(current.Values.GetValueOrDefault("available_" + target), out var available) || !available)
                throw new InvalidOperationException(target switch
                {
                    "rg_research" => "Choose a research project in a loaded mission first.",
                    "rg_freeze" or "rg_reset" => "No mission clock found. Load a timed mission.",
                    "rg_money" or "rg_rich" => "No mission bank found. Load a mission with funds.",
                    _ => "RAILGRADE time controls are unavailable. Return to mission gameplay."
                });
        }
        var wire = FormattableString.Invariant($"schema_version=1\nsession_id={current.SessionId}\nrequest_id={request}\nclient={client}\ncreated_utc={created}\naction={action}\n");
        if (enabled.HasValue) wire += enabled.Value ? "enabled=1\n" : "enabled=0\n";
        if (value.HasValue) wire += "value=" + value.Value.ToString(CultureInfo.InvariantCulture) + "\n";
        return wire;
    }

    // A stopped or crashed client must not leave time or refills locked in the game.
    private readonly string client = Guid.NewGuid().ToString("N");
    private string? leaseRoot;
    private Timer? heartbeat;

    private void RefreshLease(string root)
    {
        var path = SafePath(root, Bridge + client + ".alive");
        var temp = SafePath(root, Bridge + client + ".alive.tmp");
        try
        {
            File.WriteAllText(temp, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            File.Move(temp, path, true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private void StartLease(string root)
    {
        lock (gate)
        {
            if (leaseRoot != null && leaseRoot != root) Deactivate();
            RefreshLease(root);
            leaseRoot = root;
            heartbeat ??= new Timer(_ =>
            {
                lock (gate)
                {
                    if (leaseRoot == null) return;
                    try
                    {
                        if (Processes(leaseRoot, Executable).Length != 1) Deactivate();
                        else RefreshLease(leaseRoot);
                    }
                    // A reader can briefly block replacement on Windows. The
                    // game expires the lease if subsequent refreshes also fail.
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
            }, null, 2000, 2000);
        }
    }

    public void Deactivate()
    {
        lock (gate)
        {
            heartbeat?.Dispose();
            heartbeat = null;
            if (leaseRoot == null) return;
            try { File.Delete(SafePath(leaseRoot, Bridge + client + ".alive")); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Expires in game. */ }
            leaseRoot = null;
        }
    }

    internal static bool Acknowledged(Snapshot next, string session, string request)
    {
        if (!next.Status.Connected) return false;
        if (next.Status.SessionId != session) throw new IOException("The mission changed. Check the result in game before retrying.");
        if (next.Status.LastCommand != request) return false;
        if (!next.Success) throw new InvalidOperationException(next.Result.Length == 0 ? "RAILGRADE rejected the command." : next.Result);
        return true;
    }

    private async Task Send(GameInstallation installation, TrainerStatus status, string action, bool? enabled, int? value)
    {
        if (!await operations.WaitAsync(0)) throw new InvalidOperationException("RAILGRADE is busy. Wait for the current operation to finish.");
        try
        {
            var root = installation.Directory;
            var request = Guid.NewGuid().ToString("N");
            var session = await Task.Run(() =>
            {
                if (!installation.IsInstalled || !Supported(root, true) || !RailgradeInstaller.MatchesPackage(package, root))
                    throw new IOException("RAILGRADE files changed. Close the game and check Library Update or Install / update.");
                var current = Read(installation).Status;
                var wire = Format(current, status, action, enabled, value, request, client, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                if (enabled == true) StartLease(root);
                var pending = SafePath(root, Bridge + "command.txt");
                var temp = SafePath(root, Bridge + request + ".tmp");
                try
                {
                    File.WriteAllText(temp, wire);
                    File.Move(temp, pending); // Never replace another client's pending command.
                }
                catch (IOException e) when (File.Exists(pending))
                { throw new IOException("Another RAILGRADE command is waiting. Return to the game and try again.", e); }
                finally { File.Delete(temp); }
                return current.SessionId;
            }).ConfigureAwait(false);

            for (var i = 0; i < 80; i++)
            {
                await Task.Delay(100).ConfigureAwait(false);
                var next = Read(installation);
                if (!Acknowledged(next, session, request)) continue;
                if (!next.Status.Enabled.Values.Any(v => v)) Deactivate();
                return;
            }
            throw new TimeoutException("RAILGRADE did not acknowledge the command. Check the in-game result before repeating it.");
        }
        finally { operations.Release(); }
    }
}

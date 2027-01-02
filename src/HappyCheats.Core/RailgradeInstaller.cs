using System.Text.Json;
using static HappyCheats.Core.ModuleIO;

namespace HappyCheats.Core;

internal static class RailgradeInstaller
{
    internal const string ReceiptPath = "happycheats-railgrade-install.json";
    private const string Bin = "Railgrade/Binaries/Win64/";
    private const string Mods = Bin + "ue4ss/Mods/";
    private const string Mod = Mods + "HappyCheatsRailgrade/";
    internal const string Loader = Bin + "dwmapi.dll";
    internal const string MainScript = Mod + "Scripts/main.lua";
    internal static readonly string[] RequiredFiles =
    [
        Loader, Bin + "ue4ss/UE4SS.dll", Bin + "ue4ss/UE4SS-settings.ini", Mods + "mods.txt",
        MainScript, Mod + "Scripts/bindings.lua", Mod + "Scripts/protocol.lua", Mod + "bridge/README.txt"
    ];

    private static bool IsTrainer(string path) => path.StartsWith(Mod, StringComparison.Ordinal);

    private static Dictionary<string, string> ReadFiles(JsonElement json)
    {
        var files = Object(json, "files");
        if (files.ValueKind != JsonValueKind.Array) throw new IOException("Invalid RAILGRADE file list.");
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in files.EnumerateArray())
        {
            var path = Text(file, "path");
            var hash = Text(file, "sha256").ToUpperInvariant();
            if (!RequiredFiles.Contains(path) || hash.Length != 64 || !hash.All(Uri.IsHexDigit) || !hashes.TryAdd(path, hash))
                throw new IOException("Invalid RAILGRADE package or ownership entry for " + path);
        }
        return hashes;
    }

    private static Dictionary<string, string> ReadPackage(string package)
    {
        var json = ReadJson(SafePath(package, "package.json"));
        var builds = Object(json, "supported_builds");
        if (Object(json, "schema_version").ValueKind != JsonValueKind.Number || Text(json, "schema_version") != "2" ||
            Text(json, "game_id") != "railgrade" || Text(json, "version") != RailgradeModule.TrainerVersion ||
            Object(json, "app_id").ValueKind != JsonValueKind.String || Text(json, "app_id") != "1355090" ||
            builds.ValueKind != JsonValueKind.Array || builds.GetArrayLength() != 2)
            throw new IOException("Invalid RAILGRADE package identity or Steam build list.");
        var seen = new HashSet<string>();
        foreach (var profile in builds.EnumerateArray())
        {
            var build = Text(profile, "steam_build");
            if (Object(profile, "steam_build").ValueKind != JsonValueKind.String || !seen.Add(build) ||
                RailgradeModule.BuildForExecutable(Text(profile, "executable_sha256")) != build)
                throw new IOException("The RAILGRADE package does not match the supported Steam builds.");
        }
        var files = ReadFiles(json);
        if (files.Count != RequiredFiles.Length) throw new IOException("The RAILGRADE package is incomplete.");
        foreach (var (path, hash) in files)
            if (Hash(SafePath(package, path)) != hash) throw new IOException("RAILGRADE package checksum failed for " + path);
        return files;
    }

    private static Dictionary<string, string> ReadReceipt(string directory)
    {
        var path = SafePath(directory, ReceiptPath);
        if (!File.Exists(path)) return new();
        var json = ReadJson(path);
        if (Text(json, "module") != "railgrade") throw new IOException("Invalid RAILGRADE ownership receipt.");
        return ReadFiles(json);
    }

    private static string? CurrentHash(string directory, string path)
    {
        var target = SafePath(directory, path);
        if (Directory.Exists(target)) throw new IOException("A directory blocks the trainer file " + path);
        return File.Exists(target) ? Hash(target) : null;
    }

    internal static bool Installed(string directory) => RequiredFiles.All(path => File.Exists(SafePath(directory, path)));

    internal static bool MatchesPackage(string package, string directory)
    {
        var owned = ReadReceipt(directory);
        return ReadPackage(package).All(file => CurrentHash(directory, file.Key) == file.Value &&
            (owned.TryGetValue(file.Key, out var hash) ? hash == file.Value : !IsTrainer(file.Key)));
    }

    internal static void Install(string package, string directory) => Apply(directory, package);
    internal static void Remove(string directory) => Apply(directory, null);

    private static void CheckClosed(string directory)
    {
        if (Processes(directory, RailgradeModule.Executable).Length != 0)
            throw new IOException("Close RAILGRADE before changing trainer files.");
    }

    private sealed record Change(string Path, string? Before, string? After);

    private static void Apply(string directory, string? package)
    {
        CheckClosed(directory);
        var previous = CurrentHash(directory, ReceiptPath);
        var owned = ReadReceipt(directory);
        var changes = new List<Change>();
        var files = package == null ? null : ReadPackage(package);
        if (files != null)
        {
            // The native bootstrap goes in last, after the loader, scripts and configuration.
            foreach (var (path, hash) in files.OrderBy(file => file.Key == Loader))
            {
                var current = CurrentHash(directory, path);
                if (current != null)
                {
                    if (!owned.ContainsKey(path) && !IsTrainer(path) && current == hash) continue;
                    if (current != owned.GetValueOrDefault(path))
                        throw new IOException("Back up and move this existing or modified mod file before retrying. Preserved " + path);
                    if (current == hash) continue;
                }
                changes.Add(new(path, current, hash));
                owned[path] = hash;
            }
        }
        else
        {
            if (!owned.Keys.Any(IsTrainer)) throw new IOException("No RAILGRADE trainer ownership record. Existing files were preserved.");
            var mods = SafePath(directory, Mods.TrimEnd('/'));
            var shared = Directory.Exists(mods) && Directory.EnumerateDirectories(mods).Any(path =>
                !Path.GetFileName(path).Equals("HappyCheatsRailgrade", StringComparison.OrdinalIgnoreCase));
            foreach (var (path, hash) in owned.OrderByDescending(file => file.Key == Loader).ToArray())
            {
                if (shared && !IsTrainer(path)) continue;
                var current = CurrentHash(directory, path);
                if (current != null && current != hash) throw new IOException("Modified mod file preserved. Check " + path);
                if (current != null) changes.Add(new(path, current, null));
                owned.Remove(path);
            }
        }

        var applied = new Stack<(Change File, string? Backup)>();
        try
        {
            foreach (var file in changes)
            {
                var target = SafePath(directory, file.Path);
                var stage = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                var backup = file.Before == null ? null : stage + ".bak";
                try
                {
                    if (file.After != null)
                    {
                        CheckClosed(directory);
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Copy(SafePath(package!, file.Path), stage);
                        if (Hash(stage) != file.After) throw new IOException("RAILGRADE package changed during setup.");
                    }
                    CheckClosed(directory);
                    if (CurrentHash(directory, file.Path) != file.Before) throw new IOException("Mod file changed during setup. Preserved " + file.Path);
                    if (file.After == null) File.Move(target, backup!);
                    else if (backup == null) File.Move(stage, target);
                    else File.Replace(stage, target, backup);
                    applied.Push((file, backup));
                }
                finally { File.Delete(stage); }
            }
            if (files != null && files.Any(file => CurrentHash(directory, file.Key) != file.Value))
                throw new IOException("RAILGRADE installation verification failed.");
            CheckClosed(directory);
            if (CurrentHash(directory, ReceiptPath) != previous) throw new IOException("RAILGRADE ownership changed during setup.");
            var receipt = SafePath(directory, ReceiptPath);
            if (owned.Count == 0) File.Delete(receipt);
            else WriteJson(receipt, new { module = "railgrade", files = owned.Select(file => new { path = file.Key, sha256 = file.Value }) });
        }
        catch (Exception failure)
        {
            var errors = new List<Exception> { failure };
            foreach (var (file, backup) in applied)
            {
                try
                {
                    var target = SafePath(directory, file.Path);
                    if (CurrentHash(directory, file.Path) != file.After) throw new IOException("Concurrent edit preserved at " + target);
                    if (backup == null) File.Delete(target);
                    else if (file.After == null) File.Move(backup, target);
                    else File.Replace(backup, target, null);
                }
                catch (Exception error) { errors.Add(new IOException($"Could not restore {file.Path}. Backup {backup}.", error)); }
            }
            if (errors.Count > 1) throw new AggregateException("Inspect the retained RAILGRADE files before retrying.", errors);
            throw;
        }
        foreach (var (_, backup) in applied)
            if (backup != null) File.Delete(backup);
    }
}

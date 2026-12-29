using System.Text.Json;
using static HappyCheats.Core.ModuleIO;

namespace HappyCheats.Core;

public static class DearbnbInstaller
{
    public const string ReceiptPath = "happycheats-dearbnb-install.json";
    public const string Plugin = "BepInEx/plugins/HappyCheats.Dearbnb/HappyCheats.Dearbnb.dll";
    internal static readonly string[] RequiredFiles =
    [
        "winhttp.dll", "doorstop_config.ini", ".doorstop_version", "BepInEx/core/0Harmony.dll",
        "BepInEx/core/0Harmony20.dll", "BepInEx/core/BepInEx.dll", "BepInEx/core/BepInEx.Harmony.dll",
        "BepInEx/core/BepInEx.Preloader.dll", "BepInEx/core/HarmonyXInterop.dll", "BepInEx/core/Mono.Cecil.dll",
        "BepInEx/core/Mono.Cecil.Mdb.dll", "BepInEx/core/Mono.Cecil.Pdb.dll", "BepInEx/core/Mono.Cecil.Rocks.dll",
        "BepInEx/core/MonoMod.RuntimeDetour.dll", "BepInEx/core/MonoMod.Utils.dll", Plugin
    ];

    public sealed record Entry(string Path, string Sha256);

    private static Dictionary<string, Entry> ReadFiles(JsonElement json)
    {
        var files = Object(json, "files");
        if (files.ValueKind != JsonValueKind.Array) throw new IOException("Invalid Dearbnb file list.");
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var item in files.EnumerateArray())
        {
            var path = Text(item, "path");
            var hash = Text(item, "sha256").ToUpperInvariant();
            if (!RequiredFiles.Contains(path) || hash.Length != 64 || !hash.All(Uri.IsHexDigit) ||
                !entries.TryAdd(path, new Entry(path, hash)))
                throw new IOException("Invalid file path or checksum in Dearbnb package or ownership receipt.");
        }
        return entries;
    }

    public static IReadOnlyList<Entry> ReadPackage(string package)
    {
        var json = ReadJson(SafePath(package, "package.json"));
        var loader = Object(json, "loader");
        if (Text(json, "schema_version") != "1" || Text(json, "game_id") != "dearbnb" ||
            Text(json, "steam_app_id") != "4338180" || Text(json, "version") != DearbnbModule.TrainerVersion ||
            Text(json, "build_id") != DearbnbModule.SteamBuild ||
            !Text(json, "game_assembly_sha256").Equals(DearbnbModule.SupportedAssemblyHash, StringComparison.OrdinalIgnoreCase) ||
            Text(loader, "architecture") != "win-x64" || Text(loader, "version") != "5.4.23.5")
            throw new IOException("The Dearbnb package does not match the supported game build or loader.");
        var files = ReadFiles(json);
        if (files.Count != RequiredFiles.Length) throw new IOException("The Dearbnb package is incomplete.");
        foreach (var entry in files.Values)
            if (!Matches(package, entry)) throw new IOException("Dearbnb payload checksum failed for " + entry.Path);
        return files.Values.ToArray();
    }

    private static Dictionary<string, Entry> ReadReceipt(string root)
    {
        var path = SafePath(root, ReceiptPath);
        if (!File.Exists(path)) return new();
        var json = ReadJson(path);
        if (Text(json, "module") != "dearbnb") throw new IOException("Invalid Dearbnb ownership receipt.");
        return ReadFiles(json);
    }

    private static bool Matches(string root, Entry file)
    {
        var path = SafePath(root, file.Path);
        return File.Exists(path) && Hash(path) == file.Sha256;
    }

    public static bool Installed(string root) => RequiredFiles.All(path => File.Exists(SafePath(root, path)));

    public static bool MatchesInstalledPackage(string package, string root)
    {
        var files = ReadPackage(package);
        var owned = ReadReceipt(root);
        return owned.GetValueOrDefault(Plugin) == files.Single(f => f.Path == Plugin) && files.All(f => Matches(root, f));
    }

    public static void Install(string package, string root, Action checkGameClosed, IProgress<string>? progress = null)
    {
        checkGameClosed();
        var files = ReadPackage(package);
        var owned = ReadReceipt(root);
        var writes = new List<Entry>();
        foreach (var file in files)
        {
            var path = SafePath(root, file.Path);
            if (Directory.Exists(path)) throw new IOException("A directory blocks installation of " + file.Path);
            if (File.Exists(path))
            {
                var actual = Hash(path);
                if (!owned.TryGetValue(file.Path, out var old))
                {
                    // Reuse matching shared loader files without claiming them.
                    if (file.Path != Plugin && actual == file.Sha256) continue;
                    throw new IOException("Back up and move the unowned mod file before retrying. Preserved " + file.Path);
                }
                if (actual != old.Sha256) throw new IOException("Modified mod file preserved. Check " + file.Path);
                if (actual == file.Sha256) continue;
            }
            writes.Add(file);
        }

        var applied = new Stack<(Entry File, string? Backup)>();
        try
        {
            // Enable the loader only after the plugin and all dependencies are present.
            foreach (var file in writes.OrderBy(f => f.Path == "winhttp.dll"))
            {
                progress?.Report("Installing " + Path.GetFileName(file.Path));
                checkGameClosed();
                var target = SafePath(root, file.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var stage = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.Copy(SafePath(package, file.Path), stage);
                    if (Hash(stage) != file.Sha256) throw new IOException("Dearbnb package changed during installation.");
                    checkGameClosed();
                    string? backup = null;
                    target = SafePath(root, file.Path);
                    if (!File.Exists(target)) File.Move(stage, target);
                    else
                    {
                        if (!owned.TryGetValue(file.Path, out var old) || !Matches(root, old))
                            throw new IOException("Mod file changed during installation. Preserved " + file.Path);
                        backup = stage + ".bak";
                        File.Replace(stage, target, backup);
                    }
                    applied.Push((file, backup));
                    owned[file.Path] = file;
                }
                finally { File.Delete(stage); }
            }
            if (!files.All(file => Matches(root, file))) throw new IOException("Dearbnb installation verification failed.");
            checkGameClosed();
            SaveReceipt(root, owned);
        }
        catch (Exception failure)
        {
            var errors = new List<Exception> { failure };
            foreach (var (file, backup) in applied)
            {
                try
                {
                    var target = SafePath(root, file.Path);
                    if (!Matches(root, file)) throw new IOException("A changed file was preserved at " + target);
                    if (backup == null) File.Delete(target);
                    else File.Replace(backup, target, null);
                }
                catch (Exception ex) { errors.Add(new IOException($"Could not roll back {file.Path}. Backup {backup}.", ex)); }
            }
            if (errors.Count > 1) throw new AggregateException("Inspect the retained Dearbnb files before retrying.", errors);
            throw;
        }
        foreach (var (_, backup) in applied)
            if (backup != null) File.Delete(backup);
        progress?.Report("Dearbnb trainer installed and verified.");
    }

    private static void SaveReceipt(string root, Dictionary<string, Entry> owned) =>
        WriteJson(SafePath(root, ReceiptPath), new
        {
            module = "dearbnb", files = owned.Values.Select(f => new { path = f.Path, sha256 = f.Sha256 })
        });

    public static void Remove(string root, Action checkGameClosed, IProgress<string>? progress = null)
    {
        checkGameClosed();
        var owned = ReadReceipt(root);
        if (!owned.Remove(Plugin, out var entry)) throw new IOException("No Dearbnb trainer ownership record. Existing files were preserved.");
        var path = SafePath(root, Plugin);
        checkGameClosed();
        if (File.Exists(path))
        {
            if (!Matches(root, entry)) throw new IOException("The modified Dearbnb plugin was preserved.");
            var backup = path + "." + Guid.NewGuid().ToString("N") + ".bak";
            File.Move(path, backup);
            try { checkGameClosed(); SaveReceipt(root, owned); }
            catch { File.Move(backup, path); throw; }
            File.Delete(backup);
        }
        else SaveReceipt(root, owned);
        progress?.Report("Dearbnb trainer removed. The shared BepInEx loader remains available to other mods.");
    }
}

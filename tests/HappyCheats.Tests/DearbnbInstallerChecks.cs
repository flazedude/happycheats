using HappyCheats.Core;
using static HappyCheats.Core.DearbnbInstaller;
using static HappyCheats.Core.ModuleIO;

namespace HappyCheats.Tests;

internal static class DearbnbInstallerChecks
{
    public static int RunAll()
    {
        var root = Path.Combine(Path.GetTempPath(), "hc-dearbnb-" + Guid.NewGuid().ToString("N"));
        var package = Path.Combine(root, "package");
        var game = Path.Combine(root, "game");
        var plugin = SafePath(game, Plugin);
        var loader = SafePath(game, "winhttp.dll");
        var receipt = SafePath(game, ReceiptPath);
        var passed = 0;

        void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
            passed++;
        }
        void Reject(Action action)
        {
            try { action(); }
            catch (IOException) { passed++; return; }
            throw new Exception("Expected Dearbnb installer to reject an unsafe operation.");
        }
        void Manifest(string build = DearbnbModule.SteamBuild, IEnumerable<string>? paths = null) =>
            WriteJson(SafePath(package, "package.json"), new
            {
                schema_version = 1, game_id = "dearbnb", steam_app_id = 4338180, build_id = build,
                version = DearbnbModule.TrainerVersion, game_assembly_sha256 = DearbnbModule.SupportedAssemblyHash,
                loader = new { version = "5.4.23.5", architecture = "win-x64" },
                files = (paths ?? RequiredFiles).Select(path => new
                {
                    path, sha256 = RequiredFiles.Contains(path) ? Hash(SafePath(package, path)).ToLowerInvariant() : new string('0', 64)
                })
            });
        void Setup() => Install(package, game, () => { });
        void Uninstall() => Remove(game, () => { });

        Directory.CreateDirectory(game);
        try
        {
            foreach (var path in RequiredFiles)
            {
                var full = SafePath(package, path);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllText(full, path);
            }
            Manifest(build: "0");
            Reject(Setup);
            Manifest(paths: RequiredFiles.Except([Plugin]));
            Reject(Setup);
            Manifest(paths: RequiredFiles.Append(Plugin));
            Reject(Setup);
            Manifest(paths: RequiredFiles.Append("../foreign.dll"));
            Reject(Setup);
            Manifest();
            Reject(() => Install(package, game, () => throw new IOException("Running")));
            File.WriteAllText(loader, "foreign");
            Reject(Setup);
            Check(File.ReadAllText(loader) == "foreign", "Overwrote an existing loader.");
            File.Delete(loader);
            Reject(() => Install(package, game, () =>
            {
                if (File.Exists(loader)) throw new IOException("Game opened before the receipt was committed.");
            }));
            Check(!Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories).Any(), "Partial install survived rollback.");

            File.Copy(SafePath(package, "winhttp.dll"), loader);
            Directory.CreateDirectory(Path.GetDirectoryName(plugin)!);
            File.Copy(SafePath(package, Plugin), plugin);
            Reject(Setup);
            Reject(Uninstall);
            Check(File.Exists(plugin), "Took ownership of a foreign plugin.");
            File.Delete(plugin);
            Setup();
            Check(Installed(game) && MatchesInstalledPackage(package, game), "Installation did not verify.");
            Check(!File.ReadAllText(receipt).Contains("winhttp.dll"), "Claimed the pre-existing shared loader.");
            File.Move(receipt, receipt + ".bak");
            Check(!MatchesInstalledPackage(package, game), "Verified an unowned plugin.");
            File.Move(receipt + ".bak", receipt);
            Reject(() => Remove(game, () => throw new IOException("Running")));
            Reject(() => Remove(game, () =>
            {
                if (!File.Exists(plugin)) throw new IOException("Interrupted removal.");
            }));
            Check(MatchesInstalledPackage(package, game), "Interrupted removal did not restore the trainer.");

            File.AppendAllText(SafePath(package, Plugin), "updated");
            Reject(Setup); // Changed package without an updated checksum.
            Manifest();
            var oldReceipt = Hash(receipt);
            Reject(() => Install(package, game, () =>
            {
                if (File.ReadAllText(plugin).EndsWith("updated")) throw new IOException("Interrupted update.");
            }));
            Check(File.ReadAllText(plugin) == Plugin && Hash(receipt) == oldReceipt, "Failed update damaged the old trainer.");
            Setup();
            Check(File.ReadAllText(plugin).EndsWith("updated") && MatchesInstalledPackage(package, game), "Upgrade failed.");
            File.AppendAllText(plugin, "edited");
            Check(!MatchesInstalledPackage(package, game), "Accepted an altered trainer.");
            Reject(Setup);
            Reject(Uninstall);
            Check(File.ReadAllText(plugin).EndsWith("edited"), "Deleted a modified trainer.");
            File.Copy(SafePath(package, Plugin), plugin, true);
            Uninstall();
            Check(!Installed(game) && !File.Exists(plugin) && File.Exists(loader) &&
                File.Exists(SafePath(game, "BepInEx/core/BepInEx.dll")), "Removal did not preserve the shared loader.");
            Console.WriteLine($"PASS Dearbnb installer ({passed} offline fixture checks).");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { Directory.Delete(root, true); }
    }
}

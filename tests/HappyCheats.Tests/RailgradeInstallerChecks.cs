using HappyCheats.Core;
using static HappyCheats.Core.ModuleIO;
using static HappyCheats.Core.RailgradeInstaller;

namespace HappyCheats.Tests;

internal static class RailgradeInstallerChecks
{
    public static int RunAll()
    {
        var root = Directory.CreateTempSubdirectory("hc-railgrade-").FullName;
        var package = SafePath(root, "package");
        var game = SafePath(root, "game");
        var loader = SafePath(game, Loader);
        var script = SafePath(game, MainScript);
        var receipt = SafePath(game, ReceiptPath);
        var checks = 0;
        void Check(bool value, string message)
        {
            if (!value) throw new Exception(message);
            checks++;
        }
        void Reject(Action action)
        {
            try { action(); }
            catch (IOException) { checks++; return; }
            throw new Exception("Unsafe RAILGRADE operation succeeded.");
        }
        var current = new { steam_build = RailgradeModule.SupportedSteamBuild, executable_sha256 = RailgradeModule.SupportedExecutableHash };
        var previous = new { steam_build = RailgradeModule.PreviousSteamBuild, executable_sha256 = RailgradeModule.PreviousExecutableHash };
        void Manifest(IEnumerable<string>? paths = null, string app = "1355090", string? version = null,
            object[]? builds = null, int schema = 2, string gameId = "railgrade") =>
            WriteJson(SafePath(package, "package.json"), new
            {
                schema_version = schema, game_id = gameId,
                version = version ?? RailgradeModule.TrainerVersion, app_id = app,
                supported_builds = builds ?? [current, previous],
                files = (paths ?? RequiredFiles).Select(path => new
                {
                    path, sha256 = RequiredFiles.Contains(path) ? Hash(SafePath(package, path)).ToLowerInvariant() : new string('A', 64)
                })
            });
        void Setup() => Install(package, game);
        void Uninstall() => Remove(game);
        bool Verified() => Installed(game) && MatchesPackage(package, game);
        void Put(string file, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, content);
        }
        try
        {
            Directory.CreateDirectory(game);
            foreach (var path in RequiredFiles) Put(SafePath(package, path), path);
            Manifest(app: "0"); Reject(Setup);
            Manifest(version: "0"); Reject(Setup);
            Manifest(gameId: "other"); Reject(Setup);
            Manifest(schema: 1); Reject(Setup);
            Manifest(builds: [current]); Reject(Setup);
            Manifest(builds: [previous, previous]); Reject(Setup);
            Manifest(builds: [current, previous, current]); Reject(Setup);
            Manifest(builds: [current with { steam_build = "0" }, previous]); Reject(Setup);
            Manifest(builds: [current, previous with { executable_sha256 = new string('0', 64) }]); Reject(Setup);
            Manifest(builds: [current with { executable_sha256 = previous.executable_sha256 },
                previous with { executable_sha256 = current.executable_sha256 }]); Reject(Setup);
            Manifest(RequiredFiles.Skip(1)); Reject(Setup);
            Manifest(RequiredFiles.Append(Loader)); Reject(Setup);
            Manifest(RequiredFiles.Append("../outside.dll")); Reject(Setup);
            Manifest(RequiredFiles.Append("artwork/icon.png")); Reject(Setup);
            Manifest();
            File.AppendAllText(SafePath(package, MainScript), "corrupt");
            Reject(Setup);
            Check(!Directory.EnumerateFileSystemEntries(game).Any(), "Invalid package changed game files.");
            Put(SafePath(package, MainScript), MainScript);

            Put(loader, "foreign loader"); Reject(Setup);
            Check(File.ReadAllText(loader) == "foreign loader" && !File.Exists(script), "Foreign loader overwritten.");
            File.Delete(loader);
            Put(script, MainScript); Reject(Setup); Reject(Uninstall);
            Check(File.ReadAllText(script) == MainScript, "Claimed an existing trainer script.");
            File.Delete(script);
            Setup();
            Check(Verified(), "Fresh installation did not verify.");
            var goodReceipt = File.ReadAllText(receipt);
            File.Delete(receipt);
            Check(!Verified(), "Verified an unowned trainer.");
            Reject(Uninstall);
            Put(SafePath(game, "user.txt"), "keep");
            WriteJson(receipt, new { module = "railgrade", files = new[] { new { path = "user.txt", sha256 = Hash(SafePath(game, "user.txt")) } } });
            Reject(Uninstall); Reject(Setup);
            Check(File.ReadAllText(SafePath(game, "user.txt")) == "keep", "Forged receipt touched a user file.");
            Put(receipt, goodReceipt);

            File.Delete(script);
            Check(!Installed(game), "Missing file went undetected.");
            Setup();
            Check(Verified(), "Repair failed.");
            Put(SafePath(package, MainScript), "updated");
            Put(SafePath(package, Loader), "new loader");
            Manifest();
            // A reader allowing hashing but denying replacement blocks the final bootstrap commit.
            using (File.OpenRead(loader)) Reject(Setup);
            Check(File.ReadAllText(script) == MainScript && File.ReadAllText(receipt) == goodReceipt,
                "Interrupted upgrade lost the previous script or receipt.");
            Setup();
            Check(Verified() && File.ReadAllText(script) == "updated", "Upgrade failed.");
            using (File.OpenRead(script)) Reject(Uninstall);
            Check(Verified(), "Interrupted removal did not restore the original loader.");
            File.AppendAllText(script, " edit");
            Check(!Verified(), "Modified mod verified.");
            Reject(Setup); Reject(Uninstall);
            Check(File.ReadAllText(script) == "updated edit", "Discarded a user edit.");
            Put(script, "updated");
            Uninstall();
            Check(!Installed(game) && !File.Exists(loader) && !File.Exists(receipt) &&
                Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories).Single() == SafePath(game, "user.txt"),
                "Uninstall left trainer or staging files.");

            File.Copy(SafePath(package, Loader), loader);
            Setup();
            Check(Verified() && !File.ReadAllText(receipt).Contains("dwmapi.dll"), "Claimed a shared loader.");
            Uninstall();
            Check(File.Exists(loader) && !File.Exists(script), "Removed an unowned loader.");
            File.Delete(loader);
            Setup();
            var other = SafePath(game, "Railgrade/Binaries/Win64/ue4ss/Mods/Other/Scripts/main.lua");
            Put(other, "other mod");
            Uninstall();
            Check(!File.Exists(script) && File.Exists(loader) && File.ReadAllText(other) == "other mod", "Shared UE4SS was removed.");
            Console.WriteLine($"PASS RAILGRADE installer ({checks} offline fixture checks).");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { Directory.Delete(root, true); }
    }
}

using System.Text.Json;
using HappyCheats.Core;
using static HappyCheats.Core.ModuleIO;

namespace HappyCheats.Tests;

internal static class PhantomBladeTests
{
    private static int passed, failed;
    public static int RunAll()
    {
        passed = failed = 0;
        Run("Phantom Blade identifies the inspected executable and expanded controls", () => {
            var module = new PhantomBladeModule("."); var definition = module.Definition;
            Assert(definition.Id == "phantom-blade-zero" && definition.AppId == "4115450");
            Assert(PhantomBladeModule.SupportedSteamBuild == "26936481");
            Assert(PhantomBladeModule.TrainerVersion == "0.1.9");
            Assert(PhantomBladeModule.SupportedExecutableHash == "044F0C0436EA59B09C542A06CF7EFDA6D79513C6694E8718C5DFFF57745D4BF7");
            Assert(module.GameExecutables.SequenceEqual(new[] { "platform/steam/PBZ.exe" }));
            Assert(definition.Features.Select(f => f.Id).SequenceEqual(new[] { "pbz_health", "pbz_stamina", "pbz_damage", "pbz_guard", "pbz_heal", "pbz_refill_shachi", "pbz_speed", "pbz_regen", "pbz_walk", "pbz_jump", "pbz_gravity",
                "pbz_floor", "pbz_shachi_attack", "pbz_physical", "pbz_elemental", "pbz_resist_physical", "pbz_resist_elemental",
                "pbz_resist_poise", "pbz_cleanse", "pbz_clean_guard", "pbz_no_delay", "pbz_heavy", "pbz_charge_rate",
                "pbz_shield", "pbz_refill_shield", "pbz_ultimate", "pbz_refill_ultimate", "pbz_charges", "pbz_refill_charges",
                "pbz_shadow", "pbz_refill_shadow", "pbz_medicine", "pbz_refill_medicine", "pbz_ammo", "pbz_refill_ammo", "pbz_items", "pbz_reforge",
                "pbz_dust_bonus", "pbz_set_dust", "pbz_set_coin", "pbz_set_xp", "pbz_set_level", "pbz_set_power",
                "pbz_set_awakening", "pbz_set_corrosion", "pbz_set_days", "pbz_sprint", "pbz_jumps", "pbz_acceleration",
                "pbz_air", "pbz_save_1", "pbz_return_1", "pbz_save_2", "pbz_return_2", "pbz_forward",
                "pbz_undo" }));
            Assert(definition.Features.Select(f => f.Id).SequenceEqual(PhantomBladeModule.FeatureIds));
            Assert(definition.Features.Take(3).Select(f => f.Hotkey).SequenceEqual(new[] { "F1", "F2", "" }));
            Assert(definition.Features.Skip(3).All(f => f.Hotkey == "" && f.Name.Contains(" / ") && f.Description.Contains(" / ")));
            Assert(definition.Features.Take(2).All(f => f.IsToggle && f.Number == null));
            var damage = definition.Features[2];
            Assert(!damage.IsToggle && damage.Number == new FeatureNumber(1, 20, 2, Unit: "×"));
            Assert(definition.Features.Single(f => f.Id == "pbz_guard").IsToggle);
            foreach (var id in new[] { "pbz_items", "pbz_reforge" }) {
                var talisman = definition.Features.Single(f => f.Id == id);
                Assert(talisman is { IsToggle: true, Group: "Resources", Number: null, Choices: null });
                Assert(talisman.Description.Contains("before selling") && talisman.Description.Contains("出售前"));
            }
            Assert(definition.Features.Where(f => f.Id is "pbz_heal" or "pbz_refill_shachi").All(f => !f.IsToggle && f.Number == null));
            foreach (var id in new[] { "pbz_speed", "pbz_regen", "pbz_walk", "pbz_jump", "pbz_gravity" }) {
                var numeric = definition.Features.Single(f => f.Id == id);
                Assert(!numeric.IsToggle && numeric.ChoiceValueKey == id
                    && numeric.Number == new FeatureNumber(1, id == "pbz_regen" ? 10 : 5, 2, Unit: "×"));
            }
            Assert(definition.Features.Single(f => f.Id == "pbz_guard").Description.Contains("may bypass", StringComparison.Ordinal));
            Assert(definition.Features.Single(f => f.Id == "pbz_speed").Description.Contains("rather than world time", StringComparison.Ordinal));
            Assert(module is IFeatureValueModule);
        });
        Run("Phantom Blade installs all verified files and removes only owned files", () => {
            using var f = new Fixture();
            Assert(PhantomBladeInstaller.RequiredFiles.Length == 14);
            PhantomBladeInstaller.Install(f.Package, f.Game, () => { });
            Assert(PhantomBladeInstaller.Installed(f.Game) && PhantomBladeInstaller.MatchesPackage(f.Package, f.Game));
            Assert(Directory.Exists(SafePath(f.Game, PhantomBladeModule.BridgeRoot)));
            PhantomBladeInstaller.Remove(f.Game, () => { });
            Assert(!PhantomBladeInstaller.Installed(f.Game));
            Assert(!File.Exists(SafePath(f.Game, PhantomBladeInstaller.NativeLoader)));
        });
        Run("Phantom Blade upgrades an owned loader signature and Lua trainer together", () => {
            using var f = new Fixture();
            PhantomBladeInstaller.Install(f.Package, f.Game, () => { });
            foreach (var path in new[] { PhantomBladeInstaller.ObjectArraySignature, PhantomBladeInstaller.MainScript })
                File.WriteAllText(SafePath(f.Package, path), "new build " + path);
            f.Manifest(PhantomBladeInstaller.RequiredFiles);
            Assert(!PhantomBladeInstaller.MatchesPackage(f.Package, f.Game));
            PhantomBladeInstaller.Install(f.Package, f.Game, () => { });
            Assert(PhantomBladeInstaller.MatchesPackage(f.Package, f.Game));
            PhantomBladeInstaller.Install(f.Package, f.Game, () => { });
            PhantomBladeInstaller.Remove(f.Game, () => { });
            Assert(!File.Exists(SafePath(f.Game, PhantomBladeInstaller.ObjectArraySignature)));
            Assert(!File.Exists(SafePath(f.Game, PhantomBladeInstaller.MainScript)));
        });
        Run("Phantom Blade preserves foreign loaders before any write", () => {
            using var f = new Fixture(); f.GameFile(PhantomBladeInstaller.NativeLoader, "foreign loader");
            Fails(() => PhantomBladeInstaller.Install(f.Package, f.Game, () => { }));
            Assert(File.ReadAllText(SafePath(f.Game, PhantomBladeInstaller.NativeLoader)) == "foreign loader");
            Assert(Directory.EnumerateFiles(f.Game, "*", SearchOption.AllDirectories).Count() == 1);
        });
        Run("Phantom Blade preserves foreign and modified loader profiles", () => {
            foreach (var profile in new[] { PhantomBladeInstaller.MemberVariableLayout, PhantomBladeInstaller.ObjectArraySignature }) {
                using (var f = new Fixture()) {
                    f.GameFile(profile, "foreign profile");
                    Fails(() => PhantomBladeInstaller.Install(f.Package, f.Game, () => { }));
                    Assert(Directory.EnumerateFiles(f.Game, "*", SearchOption.AllDirectories).Count() == 1);
                    Assert(File.ReadAllText(SafePath(f.Game, profile)) == "foreign profile");
                }
                using (var f = new Fixture()) {
                    PhantomBladeInstaller.Install(f.Package, f.Game, () => { });
                    f.GameFile(profile, "user profile edit");
                    Fails(() => PhantomBladeInstaller.Install(f.Package, f.Game, () => { }));
                    PhantomBladeInstaller.Remove(f.Game, () => { });
                    Assert(File.ReadAllText(SafePath(f.Game, profile)) == "user profile edit");
                }
            }
        });
        Run("Phantom Blade preserves modified files and foreign matching files", () => {
            using var f = new Fixture();
            f.GameFile(PhantomBladeInstaller.LoaderLibrary, File.ReadAllText(SafePath(f.Package, PhantomBladeInstaller.LoaderLibrary)));
            PhantomBladeInstaller.Install(f.Package, f.Game, () => { });
            f.GameFile(PhantomBladeInstaller.MainScript, "user edit");
            Fails(() => PhantomBladeInstaller.Install(f.Package, f.Game, () => { }));
            PhantomBladeInstaller.Remove(f.Game, () => { });
            Assert(File.ReadAllText(SafePath(f.Game, PhantomBladeInstaller.MainScript)) == "user edit");
            Assert(File.Exists(SafePath(f.Game, PhantomBladeInstaller.LoaderLibrary)));
        });
        Run("Phantom Blade retains the shared loader for other mods", () => {
            using var f = new Fixture(); PhantomBladeInstaller.Install(f.Package, f.Game, () => { });
            f.GameFile("platform/steam/ue4ss/Mods/AnotherMod/Scripts/main.lua", "other mod");
            PhantomBladeInstaller.Remove(f.Game, () => { });
            Assert(File.Exists(SafePath(f.Game, PhantomBladeInstaller.NativeLoader)));
            Assert(File.Exists(SafePath(f.Game, PhantomBladeInstaller.LoaderLibrary)));
            Assert(File.Exists(SafePath(f.Game, PhantomBladeInstaller.MemberVariableLayout)));
            Assert(File.Exists(SafePath(f.Game, PhantomBladeInstaller.ObjectArraySignature)));
            Assert(!File.Exists(SafePath(f.Game, PhantomBladeInstaller.MainScript)));
        });
        Run("Phantom Blade rejects missing corrupt and escaping payload files", () => {
            foreach (var missing in PhantomBladeInstaller.RequiredFiles) {
                using var f = new Fixture(); f.Manifest(PhantomBladeInstaller.RequiredFiles.Where(p => p != missing));
                Fails(() => PhantomBladeInstaller.ReadPackage(f.Package));
            }
            using (var f = new Fixture()) {
                File.AppendAllText(SafePath(f.Package, PhantomBladeInstaller.MainScript), "corrupt");
                Fails(() => PhantomBladeInstaller.Install(f.Package, f.Game, () => { }));
                Assert(!Directory.EnumerateFiles(f.Game, "*", SearchOption.AllDirectories).Any());
            }
            using (var f = new Fixture()) {
                WriteJson(SafePath(f.Package, "package.json"), new { files = new[] { new { path = "../outside", sha256 = new string('A', 64) } } });
                Fails(() => PhantomBladeInstaller.ReadPackage(f.Package));
            }
        });
        Run("Phantom Blade interrupted installation rolls back completed writes", () => {
            using var f = new Fixture(); var checks = 0;
            Fails(() => PhantomBladeInstaller.Install(f.Package, f.Game, () => { if (++checks == 5) throw new IOException("Game started"); }));
            Assert(!Directory.EnumerateFiles(f.Game, "*", SearchOption.AllDirectories).Any());
        });
        Run("Phantom Blade compatibility is rechecked before installation", () => {
            using var f = new Fixture(); f.GameFile(PhantomBladeModule.Executable, "unsupported executable");
            var installation = new GameInstallation(f.Game, PhantomBladeModule.SupportedSteamBuild, true, false, false, true, "stale discovery");
            Fails(() => new PhantomBladeModule(f.Root).InstallAsync(installation).GetAwaiter().GetResult());
            Assert(!File.Exists(SafePath(f.Game, PhantomBladeInstaller.NativeLoader)));
        });
        Run("Phantom Blade fresh status requires schema version session and matching process", () => {
            Assert(Parse(Status()).Status.Ready);
            Assert(Parse(Status(pid: 0)).Status.Ready);
            Assert(!Parse(Status(pid: 99)).Status.Connected);
            Assert(!Parse(Status(version: "0.1.7")).Status.Connected);
            Assert(!Parse(Status(version: "0.1.8")).Status.Connected);
            Assert(!Parse(Status(schema: 2)).Status.Connected);
            Assert(!Parse(Status(session: "bad\naction=pbz_health")).Status.Connected);
            var now = DateTime.UtcNow;
            Assert(!PhantomBladeModule.ParseSnapshot(Status(), now.AddSeconds(-7), now.AddMinutes(-1), 42, now).Status.Connected);
            Assert(!PhantomBladeModule.ParseSnapshot(Status(), now.AddSeconds(3), now.AddMinutes(-1), 42, now).Status.Connected);
            Assert(!PhantomBladeModule.ParseSnapshot(Status(), now.AddSeconds(-1), now, 42, now).Status.Connected);
            Assert(PhantomBladeModule.ParseSnapshot(Status(), now.AddSeconds(2), now.AddMinutes(-1), 42, now).Status.Ready);
        });
        Run("Phantom Blade missing availability fails closed", () => {
            var current = Parse(Status()).Status;
            var unavailable = current with { Values = new Dictionary<string, string>() };
            Fails(() => Command(unavailable, unavailable, "pbz_health", true));
            Fails(() => Command(unavailable, unavailable, "pbz_damage", null, 2));
            Assert(Command(current, current, "pbz_health", true).Contains("action=pbz_health\nenabled=1\n"));
        });
        Run("Phantom Blade talisman toggles stop independently when one item is unavailable", () => {
            var ready = Parse(Status()).Status;
            const string reason = "Check the backpack. / 请检查背包。";
            foreach (var (id, other) in new[] { ("pbz_items", "pbz_reforge"), ("pbz_reforge", "pbz_items") }) {
                var unavailable = ready with {
                    Enabled = new Dictionary<string, bool> { [id] = true },
                    Values = new Dictionary<string, string>(ready.Values) { ["available_" + id] = "False", ["reason_" + id] = reason }
                };
                try {
                    Command(unavailable, unavailable, id, true);
                    throw new Exception("Expected talisman refill failure.");
                } catch (InvalidOperationException error) { Assert(error.Message == reason); }
                Assert(Command(unavailable, unavailable, id, false).Contains($"action={id}\nenabled=0\n"));
                Assert(Command(unavailable, unavailable, other, true).Contains($"action={other}\nenabled=1\n"));
                Assert(Command(unavailable, unavailable, "pbz_medicine", true).Contains("action=pbz_medicine\nenabled=1\n"));
            }
        });
        Run("Phantom Blade explicit intent and current session gate every command", () => {
            var current = Parse(Status()).Status;
            Fails(() => Command(current, current, "pbz_health", null));
            Fails(() => Command(current, current, "pbz_damage", true, 2));
            Fails(() => Command(current, current, "unknown", true));
            Fails(() => Command(current, current, "pbz_health\naction=disable_all", true));
            Fails(() => Command(current, current with { SessionId = "previous-session" }, "pbz_health", true));
            Fails(() => PhantomBladeModule.FormatCommand(current, current, "pbz_health", true, "bad\nrequest", 1));
            Fails(() => PhantomBladeModule.FormatCommand(current, current, "pbz_health", true, Guid.NewGuid().ToString("N"), 0));
        });
        Run("Phantom Blade bounded multiplier never permits fractional or extraneous amounts", () => {
            var current = Parse(Status()).Status;
            Assert(Command(current, current, "pbz_damage", null).EndsWith("amount=2\n", StringComparison.Ordinal));
            foreach (var value in new[] { 1m, 2m, 20m })
                Assert(Command(current, current, "pbz_damage", null, value).EndsWith("amount=" + value + "\n", StringComparison.Ordinal));
            foreach (var value in new[] { 0m, -1m, 1.5m, 21m, decimal.MaxValue })
                Fails(() => Command(current, current, "pbz_damage", null, value));
            Fails(() => Command(current, current, "pbz_health", true, 2));
            Fails(() => Command(current, current, "disable_all", null, 2));
            var previous = System.Globalization.CultureInfo.CurrentCulture;
            try {
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
                Assert(Command(current, current, "pbz_damage", null, 20).EndsWith("amount=20\n", StringComparison.Ordinal));
            } finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
        });
        Run("Phantom Blade cleanup works without readiness but retains connection and session gates", () => {
            var current = Parse(Status()).Status with { Ready = false, Values = new Dictionary<string, string>() };
            foreach (var feature in new[] { "pbz_health", "pbz_stamina", "pbz_guard" }) {
                Assert(Command(current, current, feature, false).Contains("enabled=0\n"));
                Fails(() => Command(current, current, feature, true));
            }
            Assert(Command(current, current, "disable_all", null).Contains("action=disable_all\n"));
            Assert(Command(current, current, "pbz_damage", null, 1).EndsWith("amount=1\n", StringComparison.Ordinal));
            Fails(() => Command(current, current, "pbz_damage", null, 2));
            Fails(() => Command(current with { Connected = false }, current, "disable_all", null));
            Fails(() => Command(current with { Connected = false }, current, "pbz_damage", null, 1));
            Fails(() => Command(current, current with { SessionId = "previous-session" }, "disable_all", null));
        });
        Run("Phantom Blade manual refills are one-shot commands with explicit availability", () => {
            var current = Parse(Status()).Status;
            foreach (var feature in new[] { "pbz_heal", "pbz_refill_shachi" }) {
                var wire = Command(current, current, feature, null);
                Assert(wire.Contains("action=" + feature + "\nenabled=0\n", StringComparison.Ordinal) && !wire.Contains("amount=", StringComparison.Ordinal));
                Fails(() => Command(current, current, feature, true));
                Fails(() => Command(current, current, feature, false));
                Fails(() => Command(current, current, feature, null, 1));
                Fails(() => Command(current with { Ready = false }, current, feature, null));
                Fails(() => Command(current with { Values = new Dictionary<string, string>() }, current, feature, null));
            }
            Assert(Command(current, current, "pbz_guard", true).Contains("action=pbz_guard\nenabled=1\n", StringComparison.Ordinal));
            Fails(() => Command(current, current, "pbz_guard", null));
            Fails(() => Command(current, current, "pbz_guard", true, 2));
        });
        Run("Phantom Blade additional numeric controls enforce independent ranges and invariant wire format", () => {
            var current = Parse(Status()).Status;
            var previous = System.Globalization.CultureInfo.CurrentCulture;
            try {
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("ar-SA");
                foreach (var feature in new[] { "pbz_speed", "pbz_regen", "pbz_walk", "pbz_jump", "pbz_gravity" }) {
                    var maximum = feature == "pbz_regen" ? 10 : 5;
                    Assert(Command(current, current, feature, null).EndsWith("amount=2\n", StringComparison.Ordinal));
                    foreach (var value in new[] { 1m, 2m, (decimal)maximum })
                        Assert(Command(current, current, feature, null, value).EndsWith("amount=" + value.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\n", StringComparison.Ordinal));
                    foreach (var value in new[] { 0m, -1m, 1.5m, maximum + 1m, decimal.MaxValue })
                        Fails(() => Command(current, current, feature, null, value));
                    Fails(() => Command(current, current, feature, true, 2));
                    Fails(() => Command(current, current, feature, false, 2));
                    var unavailable = current with { Ready = false, Values = new Dictionary<string, string>() };
                    Assert(Command(unavailable, unavailable, feature, null, 1).EndsWith("amount=1\n", StringComparison.Ordinal));
                    Fails(() => Command(unavailable, unavailable, feature, null, 2));
                    Fails(() => Command(unavailable with { Connected = false }, unavailable, feature, null, 1));
                    Fails(() => Command(unavailable, unavailable with { SessionId = "previous-session" }, feature, null, 1));
                }
            } finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
        });
        Run("Phantom Blade expansion dispatches bounded values, explicit toggles and one-shot actions", () => {
            var current = Parse(Status()).Status;
            var loading = current with { Ready = false, Values = new Dictionary<string, string>() };
            var controls = new PhantomBladeModule(".").Definition.Features;
            Assert(controls.Count == 56 && controls.Select(f => f.Id).Distinct().Count() == 56);
            foreach (var feature in controls.Skip(11)) {
                var id = feature.Id;
                var stale = current with { SessionId = "stale-session" };
                Fails(() => Command(current, stale, id, feature.IsToggle ? true : null, feature.Number?.DefaultValue));
                if (feature.IsToggle) {
                    Assert(Command(current, current, id, true).Contains("enabled=1\n"));
                    Assert(Command(loading, loading, id, false).Contains("enabled=0\n"));
                    Fails(() => Command(loading, loading, id, true));
                    Fails(() => Command(current, current, id, null));
                    Fails(() => Command(current, current, id, true, 1));
                } else if (feature.Number is { } range) {
                    Assert(range.Step == 1 && feature.ChoiceValueKey != null);
                    foreach (var value in new[] { range.Minimum, range.DefaultValue, range.Maximum })
                        Assert(Command(current, current, id, null, value).EndsWith(FormattableString.Invariant($"amount={value}\n"), StringComparison.Ordinal));
                    foreach (var invalid in new decimal?[] { null, range.Minimum - 1, range.Maximum + 1, range.Minimum + .5m })
                        Fails(() => Command(current, current, id, null, invalid));
                    Fails(() => Command(current, current, id, false, range.DefaultValue));
                    Fails(() => Command(loading, loading, id, null, range.Maximum));
                    if (id.StartsWith("pbz_set_", StringComparison.Ordinal)) {
                        Fails(() => Command(loading, loading, id, null, range.Minimum));
                        Fails(() => Command(loading, loading, id, null, 1));
                    } else Assert(Command(loading, loading, id, null, range.Minimum).Contains("enabled=0\n"));
                } else {
                    Assert(Command(current, current, id, null).Contains($"action={id}\nenabled=0\n"));
                    Fails(() => Command(loading, loading, id, null));
                    Fails(() => Command(current, current, id, false));
                    Fails(() => Command(current, current, id, null, 1));
                }
            }
            Assert(Parse(Status()).Status.Values["XP / 经验"] == "1234");
        });
        Run("Phantom Blade acknowledgement ignores gaps and old responses, rejects failed matching responses", () => {
            var gap = new PhantomBladeModule.Snapshot(TrainerStatus.Offline(), false, "");
            Assert(!PhantomBladeModule.AcceptAcknowledgement(gap, "session-123456", "requested"));
            Assert(!PhantomBladeModule.AcceptAcknowledgement(Parse(Status(command: "old", success: true)), "session-123456", "requested"));
            Assert(PhantomBladeModule.AcceptAcknowledgement(Parse(Status(command: "requested", success: true)), "session-123456", "requested"));
            Fails(() => PhantomBladeModule.AcceptAcknowledgement(Parse(Status(command: "requested")), "session-123456", "requested"));
            Fails(() => PhantomBladeModule.AcceptAcknowledgement(Parse(Status(session: "changed-session", command: "requested", success: true)), "session-123456", "requested"));
        });
        Run("Phantom Blade status publication gaps retry without accepting oversized files", () => {
            using var f = new Fixture(); var relative = PhantomBladeModule.BridgeRoot + "status.json"; var path = SafePath(f.Game, relative);
            var snapshot = PhantomBladeModule.ReadSnapshotFile(path, DateTime.UtcNow.AddMinutes(-1), 42, () => f.GameFile(relative, Status().GetRawText()));
            Assert(snapshot.Status.Ready);
            f.GameFile(relative, new string(' ', 16_385)); var retries = 0;
            Assert(!PhantomBladeModule.ReadSnapshotFile(path, DateTime.UtcNow.AddMinutes(-1), 42, () => retries++).Status.Connected);
            Assert(retries == 0);
        });
        Console.WriteLine($"Phantom Blade tests: {passed} passed, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }

    private static JsonElement Status(int pid = 42, string version = PhantomBladeModule.TrainerVersion, int schema = 1, string session = "session-123456", string command = "", bool success = false) => JsonSerializer.SerializeToElement(new {
        schema_version = schema, version, process_id = pid, session_id = session, ready = true, message = "Ready",
        enabled = new { pbz_health = false, pbz_stamina = false }, values = new { pbz_health = 100, pbz_stamina = 25, pbz_damage = 1, pbz_set_xp = 1234 },
        available = PhantomBladeModule.FeatureIds.ToDictionary(id => id, _ => true), last_command = command, last_success = success, last_message = "result"
    });
    private static PhantomBladeModule.Snapshot Parse(JsonElement json) { var now = DateTime.UtcNow; return PhantomBladeModule.ParseSnapshot(json, now, now.AddMinutes(-1), 42, now); }
    private static string Command(TrainerStatus current, TrainerStatus requested, string action, bool? enabled, decimal? amount = null) => PhantomBladeModule.FormatCommand(current, requested, action, enabled, "6c3962171e544382a06f94038a2b83df", 1234567890, amount);
    private static void Assert(bool condition) { if (!condition) throw new Exception("Assertion failed."); }
    private static void Fails(Action action) { try { action(); } catch { return; } throw new Exception("Expected operation rejection."); }
    private static void Run(string name, Action action) { try { action(); passed++; Console.WriteLine("PASS " + name); } catch (Exception error) { failed++; Console.WriteLine("FAIL " + name + ": " + error); } }

    private sealed class Fixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "HappyCheats-PhantomBlade-tests-" + Guid.NewGuid().ToString("N"));
        public string Package => Path.Combine(Root, "payload", "phantom-blade-zero");
        public string Game => Path.Combine(Root, "game");
        public Fixture() {
            Directory.CreateDirectory(Game);
            foreach (var path in PhantomBladeInstaller.RequiredFiles) Put(Package, path, "fixture " + path);
            Manifest(PhantomBladeInstaller.RequiredFiles);
        }
        public void GameFile(string path, string content) => Put(Game, path, content);
        private static void Put(string root, string path, string content) { var target = SafePath(root, path); Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.WriteAllText(target, content); }
        public void Manifest(IEnumerable<string> paths) => WriteJson(SafePath(Package, "package.json"), new { files = paths.Select(path => new { path, sha256 = Hash(SafePath(Package, path)) }) });
        public void Dispose() {
            var temporary = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var resolved = Path.GetFullPath(Root);
            if (!resolved.StartsWith(temporary, StringComparison.OrdinalIgnoreCase) || !Path.GetFileName(resolved).StartsWith("HappyCheats-PhantomBlade-tests-", StringComparison.Ordinal)) throw new IOException("Invalid test cleanup path.");
            Directory.Delete(resolved, true);
        }
    }
}

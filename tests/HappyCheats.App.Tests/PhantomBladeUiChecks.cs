using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HappyCheats.App;
using HappyCheats.Core;

namespace HappyCheats.App.Tests;

internal static class PhantomBladeUiChecks
{
    public static object Run(MainWindow main, string? artifacts)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var library = (ListBox)main.FindName("Library");
        var originalSelection = library.SelectedItem;
        var originalLanguage = Localization.Language;
        var originalTheme = ThemeManager.IsLight ? "light" : "dark";
        var originalWidth = main.Width; var originalHeight = main.Height;
        var busy = typeof(MainWindow).GetField("_busy", flags)!;
        var refresh = typeof(MainWindow).GetMethod("RefreshBindings", flags)!;
        var sendNumber = typeof(MainWindow).GetMethod("SendNumberAsync", flags)!;
        var sendFeature = typeof(MainWindow).GetMethod("SendFeatureAsync", flags)!;
        var originalBusy = busy.GetValue(main);
        var game = main.Games.Single(item => item.Id == "phantom-blade-zero");
        var gameIndex = main.Games.IndexOf(game);
        var definition = game.Module.Definition;
        var assertions = 0;
        void Check(bool condition, string message) { assertions++; if (!condition) throw new InvalidOperationException("Phantom Blade UI: " + message); }
        Check(game.Module is PhantomBladeModule && game.Module is IFeatureValueModule && definition.AppId == "4115450", "Steam module is missing");
        Check(game.Module.GameExecutables.SequenceEqual(new[] { "platform/steam/PBZ.exe" }), "menu target must be the real executable, not the launcher");
        Check(definition.Features.Count == 54 && definition.Features.Take(11).Select(f => f.Id).SequenceEqual(new[] { "pbz_health", "pbz_stamina", "pbz_damage", "pbz_guard", "pbz_heal", "pbz_refill_shachi", "pbz_speed", "pbz_regen", "pbz_walk", "pbz_jump", "pbz_gravity" }), "requested controls differ");
        Check(definition.Features.Take(3).Select(f => f.Hotkey).SequenceEqual(new[] { "F1", "F2", "" })
            && definition.Features.Skip(3).All(f => f.Hotkey == ""), "new controls and damage editor must not advertise fixed-value hotkeys");
        Check(definition.Features[2].Number == new FeatureNumber(1, 20, 2, Unit: "×") && definition.Features[2].ChoiceValueKey == "pbz_damage", "multiplier range or confirmation key differs");
        Check(definition.Features[2].Description.Contains("Game stat recalculation may cancel it.", StringComparison.Ordinal), "CurrentValue recalculation limit must be visible");
        foreach (var uri in new[] { GameArtwork.IconUri(game.Id), GameArtwork.LogoUri(game.Id) }) {
            var bitmap = BitmapFrame.Create(uri, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            Check(bitmap.PixelWidth > 0 && bitmap.PixelHeight > 0, "bundled artwork did not load offline");
        }

        var module = new FixtureModule(definition);
        var fixture = new GameItem(module) { Installation = module.Installation, Status = module.Status };
        var ready = module.Status;
        void Update(TrainerStatus status, bool working = false) {
            fixture.Status = module.Status = status; busy.SetValue(main, working); refresh.Invoke(main, null); main.UpdateLayout();
        }
        void Number(FeatureItem feature) => ((Task)sendNumber.Invoke(main, new object[] { feature })!).GetAwaiter().GetResult();
        void Feature(FeatureDefinition feature) => ((Task)sendFeature.Invoke(main, new object[] { feature })!).GetAwaiter().GetResult();
        main.Games[gameIndex] = fixture;
        try {
            library.SelectedItem = fixture; main.SetLanguage("en", persist: false); Update(ready);
            var health = main.Features.Single(f => f.Definition.Id == "pbz_health");
            var damage = main.Features.Single(f => f.Definition.Id == "pbz_damage");
            Check(main.Features.All(f => f.CanUse) && damage.HotkeyVisibility == Visibility.Collapsed, "ready state or numeric hotkey visibility is wrong");
            Check(damage.ConfirmedNumberLabel.EndsWith("1", StringComparison.Ordinal), "confirmed multiplier is missing");
            damage.NumberText = "7";
            Number(damage);
            Check(module.Values.SequenceEqual(new[] { ("pbz_damage", 7m) }) && module.Commands.Count == 0, "numeric editor dispatched a toggle or default amount");
            Check(damage.ConfirmedNumberLabel.EndsWith("1", StringComparison.Ordinal) && damage.NumberText == "7", "unconfirmed multiplier was displayed optimistically or draft was replaced");
            var confirmed = ready with { Values = new Dictionary<string, string>(ready.Values) { ["pbz_damage"] = "7" } };
            Update(confirmed);
            Check(ReferenceEquals(damage, main.Features.Single(f => f.Definition.Id == "pbz_damage")) && damage.NumberText == "7"
                && damage.ConfirmedNumberLabel.EndsWith("7", StringComparison.Ordinal), "polling replaced controls, lost the draft, or ignored confirmed value");
            damage.NumberText = "12";
            Update(confirmed);
            Check(damage.NumberText == "12" && damage.ConfirmedNumberLabel.EndsWith("7", StringComparison.Ordinal), "fresh status overwrote unfinished input");
            foreach (var invalid in new[] { "0", "21", "1.5", "NaN", "1,000" }) {
                damage.NumberText = invalid; var count = module.Values.Count; Number(damage);
                Check(module.Values.Count == count && damage.NumberErrorVisibility == Visibility.Visible, "invalid multiplier was sent: " + invalid);
            }
            damage.NumberText = "12";
            var unavailable = confirmed with { Values = new Dictionary<string, string>(confirmed.Values) { ["available_pbz_damage"] = "False" } };
            Update(unavailable); var blockedCount = module.Values.Count; Number(damage);
            Check(!damage.CanUse && health.CanUse && module.Values.Count == blockedCount + 1, "damage status leaked to health or blocked a clicked command");
            blockedCount = module.Values.Count;
            Update(confirmed, working: true); Number(damage);
            Check(main.Features.All(f => !f.CanUse) && !main.CanDisableAll && module.Values.Count == blockedCount, "busy state permitted dispatch");
            Update(TrainerStatus.Offline()); Number(damage);
            Check(main.Features.All(f => !f.CanUse) && damage.ConfirmedNumberVisibility == Visibility.Collapsed && module.Values.Count == blockedCount + 1, "disconnected state retained confirmation or blocked click dispatch");
            Update(confirmed with { Ready = false, Message = "Phantom Blade Zero player discovery failed." });
            Check(main.Features.All(f => !f.CanUse && f.StateLabel == "Phantom Blade Zero player discovery failed."), "player detection failure was hidden behind waiting for gameplay");
            Update(confirmed with { Ready = false, Message = "Phantom Blade Zero player discovery failed." }, working: true);
            Check(main.Features.All(f => f.StateLabel != "Phantom Blade Zero player discovery failed."), "player diagnostics hid a working operation");
            Update(confirmed with { Ready = false, Enabled = new Dictionary<string, bool> { ["pbz_health"] = true, ["pbz_stamina"] = false } });
            Check(main.CanDisableAll && health.CanUse && main.Features.Where(f => f != health).All(f => !f.CanUse), "active-toggle cleanup disappeared when player was unavailable");
            Feature(health.Definition);
            Check(module.Commands.Last() == "pbz_health=False", "cleanup did not send explicit toggle off");
            Feature(new FeatureDefinition("disable_all", "Disable all", "", ""));
            Check(module.Commands.Last() == "disable_all=" && module.Status.Values["pbz_damage"] == "1", "disable all did not reach the fixture's multiplier restoration");
            Update(confirmed);
            foreach (var id in new[] { "pbz_speed", "pbz_regen", "pbz_walk", "pbz_jump", "pbz_gravity" }) {
                var numeric = main.Features.Single(f => f.Definition.Id == id);
                Check(numeric.Definition.Number == new FeatureNumber(1, id == "pbz_regen" ? 10 : 5, 2, Unit: "×")
                    && numeric.HotkeyVisibility == Visibility.Collapsed, "additional numeric editor metadata differs: " + id);
                numeric.NumberText = id == "pbz_regen" ? "10" : "5";
                var previousCommands = module.Commands.Count;
                Number(numeric);
                Check(module.Values.Last() == (id, id == "pbz_regen" ? 10m : 5m) && module.Commands.Count == previousCommands,
                    "numeric control did not route its explicit amount: " + id);
            }
            foreach (var id in new[] { "pbz_heal", "pbz_refill_shachi" }) {
                Feature(definition.Features.Single(f => f.Id == id));
                Check(module.Commands.Last() == id + "=", "manual refill was sent as a toggle: " + id);
            }
            Feature(definition.Features.Single(f => f.Id == "pbz_guard"));
            Check(module.Commands.Last() == "pbz_guard=True", "damage guard did not send explicit On");
            Update(module.Status with { Ready = false });
            Feature(definition.Features.Single(f => f.Id == "pbz_guard"));
            Check(module.Commands.Last() == "pbz_guard=False", "damage guard did not permit explicit Off while unavailable");
            Update(confirmed);

            foreach (var control in definition.Features.Skip(11)) {
                var row = main.Features.Single(feature => feature.Definition.Id == control.Id);
                if (control.Number is { } range) {
                    Check(row.ConfirmedNumberVisibility == Visibility.Visible, "missing confirmed value for " + control.Id);
                    row.NumberText = range.Maximum.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    Number(row);
                    Check(module.Values.Last() == (control.Id, range.Maximum), "editor dispatch failed for " + control.Id);
                } else {
                    Feature(control);
                    Check(module.Commands.Last() == control.Id + (control.IsToggle ? "=True" : "="), "wrong intent for " + control.Id);
                    if (control.IsToggle) {
                        Update(module.Status with { Ready = false });
                        Feature(control);
                        Check(module.Commands.Last() == control.Id + "=False", "explicit off during loads failed for " + control.Id);
                    }
                }
                Update(confirmed);
            }
            var discoveryReasons = new[] {
                "Controlled player is unavailable", "Player controller is unavailable", "Player class is unavailable",
                "Local-player class is unavailable", "Local-player lookup failed", "Local player is unavailable",
                "Local-player class check failed", "Controller does not belong to a local player",
                "Local-player controller lookup failed", "Local player does not own this controller",
                "Controlled-pawn lookup failed", "Controller possession does not match the player",
                "Player-controller lookup failed", "Player ownership does not match the controller",
                "Player-class check failed", "Controlled pawn is not the Phantom Blade Zero player class",
                "Player world is unavailable", "Player-world lookup failed", "Player-controller discovery failed",
                "More than one locally controlled Phantom Blade Zero player is available"
            };
            var healthReasons = new[] {
                "Phantom Blade Zero health restore API is unavailable.",
                "Phantom Blade Zero health values are unavailable.",
                "Phantom Blade Zero health restore requires a living player.",
                "Phantom Blade Zero health restore target changed.",
                "Phantom Blade Zero health restore was rejected. Choose Disable all before retrying.",
                "Phantom Blade Zero health restore call failed. Choose Disable all before retrying.",
                "Phantom Blade Zero health restore could not be verified. Choose Disable all before retrying."
            };
            foreach (var language in new[] { "en", "zh" })
            foreach (var theme in new[] { "dark", "light" }) {
                main.SetLanguage(language, persist: false); main.SetTheme(theme, persist: false);
                main.Width = 1180; main.Height = 820;
                ((ScrollViewer)main.FindName("DetailScroll")).ScrollToTop(); main.UpdateLayout();
                Check(damage.NumberText == "12" && damage.ConfirmedNumberLabel.EndsWith("7", StringComparison.Ordinal), "language/theme refresh lost draft or confirmed value");
                Check(Localization.ValueLabel("pbz_damage") == (language == "en" ? "Attack multiplier" : "攻击力倍率")
                    && Localization.ValueLabel("pbz_stamina") == (language == "en" ? "Sha-Chi" : "杀气"), "resource labels expose protocol identifiers");
                Check(Localization.ValueLabel("pbz_discovery") == (language == "en" ? "Player detection details" : "玩家检测详情"), "player diagnostic label exposes its protocol identifier");
                var translatedReasons = new HashSet<string>(StringComparer.Ordinal);
                foreach (var reason in discoveryReasons) {
                    var message = "Phantom Blade Zero player detection: " + reason + ".";
                    var translated = Localization.Message(message);
                    Check(language == "en" ? translated == message
                        : translated.StartsWith("影之刃零玩家检测：", StringComparison.Ordinal) && translated.EndsWith("。", StringComparison.Ordinal)
                            && !translated.Contains(reason, StringComparison.Ordinal), "player detection stage is not translated: " + reason);
                    Check(translatedReasons.Add(translated), "different player detection failures share a generic translation");
                }
                const string missingPlayerClass = "Phantom Blade Zero player detection: Player class is unavailable.";
                Update(confirmed with { Ready = false, Message = missingPlayerClass,
                    Values = new Dictionary<string, string>(confirmed.Values) { ["pbz_discovery"] = "fixture runtime detail" } });
                Check(main.Features.All(f => !f.CanUse && f.StateLabel == Localization.Message(missingPlayerClass)), "feature rows omit the localized player detection reason");
                Check(module.Status.Values["pbz_discovery"] == "fixture runtime detail", "localization altered runtime diagnostic details");
                foreach (var healthReason in healthReasons) {
                    var healthFailure = confirmed with {
                        Values = new Dictionary<string, string>(confirmed.Values) {
                            ["available_pbz_health"] = "False", ["reason_pbz_health"] = healthReason,
                            ["diagnostic_pbz_health_error"] = "fixture native error"
                        }
                    };
                    Update(healthFailure);
                    Check(!health.CanUse && health.StateLabel == Localization.Message(healthReason)
                        && main.Features.Where(f => f != health).All(f => f.CanUse), "health failure must explain only the affected control");
                    Check(language == "en" ? health.StateLabel == healthReason : health.StateLabel != healthReason,
                        "health recovery reason is not translated");
                    Check(!main.ValuesLine.Contains("fixture native error", StringComparison.Ordinal), "technical health errors leaked into the values display");
                    Update(healthFailure, working: true);
                    Check(health.StateLabel != Localization.Message(healthReason), "health error hid working state");
                    Update(healthFailure with { Enabled = new Dictionary<string, bool> { ["pbz_health"] = true } });
                    Check(health.CanUse, "health failure removed explicit off/cleanup");
                }
                Update(confirmed);
                if (language == "zh") {
                    Check(fixture.Name == "影之刃零" && main.Features.Take(3).All(f => f.Name != f.Definition.Name && f.Description != f.Definition.Description)
                        && main.Features.Skip(3).All(f => f.Name.Contains(" / ", StringComparison.Ordinal) && f.Description.Contains(" / ", StringComparison.Ordinal)), "Chinese labels or bilingual module descriptions are missing");
                    Check(damage.Description.Contains("游戏重新计算属性时可能取消倍率。", StringComparison.Ordinal), "Chinese multiplier description omits recalculation limit");
                    Check(Localization.Message("This Phantom Blade Zero build needs a compatibility check.") == "此影之刃零版本需要兼容性检查。", "Chinese compatibility status is missing");
                    Check(Localization.Message("Phantom Blade Zero trainer paused: fixture") == "影之刃零修改器已暂停：fixture", "Chinese diagnostic prefix lost its detail");
                    Check(Localization.Message("Phantom Blade Zero owned attribute set is unavailable.") == "无法确认影之刃零玩家的属性归属，当前不可用。"
                        && Localization.Message("The player's owned attribute set is unavailable.") == "无法确认玩家的属性归属，当前不可用。", "CurrentValue ownership failures are not translated");
                    Check(Localization.Message("Attack power multiplier is already applied.") == "此攻击力倍率已应用。"
                        && Localization.Message("Attack restoration is pending; keep HappyCheats connected.") == "正在等待恢复攻击力，请保持 HappyCheats 连接。", "multiplier state or pending restoration message is misleading");
                    Check(Localization.Message("Experimental Phantom Blade Zero trainer connected. Gameplay effects are unverified.") == "影之刃零实验性修改器已连接；游戏内效果尚未验证。", "runtime limitation must remain visible in Chinese");
                } else Check(main.Features.All(f => f.Name == f.Definition.Name && f.Description == f.Definition.Description), "English labels differ from the module");
                var buttons = Descendants<Button>(main).Where(button => button.Tag is FeatureItem).ToArray();
                Check(buttons.Length == definition.Features.Count && buttons.All(button => button.IsEnabled), "all enabled control buttons must render");
                foreach (var size in new[] { (1180, 820), (854, 534) }) {
                    main.Width = size.Item1; main.Height = size.Item2; main.UpdateLayout();
                    if (artifacts != null) {
                        Capture(main, Path.Combine(artifacts, $"phantom-blade-{theme}-{language}-{size.Item1}.png"));
                        ((ScrollViewer)main.FindName("DetailScroll")).ScrollToBottom(); main.UpdateLayout();
                        Capture(main, Path.Combine(artifacts, $"phantom-blade-{theme}-{language}-{size.Item1}-bottom.png"));
                        ((ScrollViewer)main.FindName("DetailScroll")).ScrollToTop(); main.UpdateLayout();
                    }
                }
            }
        } finally {
            busy.SetValue(main, originalBusy); main.Width = originalWidth; main.Height = originalHeight;
            main.SetLanguage(originalLanguage, persist: false); main.SetTheme(originalTheme, persist: false);
            main.Games[gameIndex] = game; library.SelectedItem = originalSelection; refresh.Invoke(main, null);
        }
        return new { Screen = "phantom-blade-zero", Assertions = assertions, Controls = definition.Features.Count, NumericRouting = true, RetainedDraft = true,
            Cleanup = true, EnglishAndChinese = true, LightAndDark = true, NoGameCommands = true };
    }
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }
    private static void Capture(MainWindow main, string path) {
        var content = (FrameworkElement)main.Content;
        var target = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth), (int)Math.Ceiling(content.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        target.Render(content); var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(target));
        using var file = File.Create(path); encoder.Save(file);
    }
    private sealed class FixtureModule(GameDefinition definition) : IGameModule, IFeatureValueModule
    {
        public GameDefinition Definition { get; } = definition;
        public GameInstallation Installation { get; } = new("C:/PhantomBladeUiFixture", "fixture", true, true, true, true, "Fixture only");
        public TrainerStatus Status { get; set; } = new(true, true, "Fixture only", "phantom-blade-ui-fixture", new Dictionary<string, bool>(),
            InitialValues(definition));
        private static Dictionary<string, string> InitialValues(GameDefinition definition) {
            var values = definition.Features.ToDictionary(feature => "available_" + feature.Id, _ => "True");
            foreach (var feature in definition.Features.Where(feature => feature.Number != null)) values[feature.ChoiceValueKey!] = feature.Number!.Minimum.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return values;
        }
        public List<string> Commands { get; } = new();
        public List<(string, decimal)> Values { get; } = new();
        public Task SetValueAsync(GameInstallation installation, TrainerStatus status, string featureId, decimal value) { Values.Add((featureId, value)); return Task.CompletedTask; }
        public Task SendAsync(GameInstallation installation, TrainerStatus status, string featureId, bool? enabled = null) {
            Commands.Add(featureId + "=" + enabled);
            var effects = new Dictionary<string, bool>(Status.Enabled); var values = new Dictionary<string, string>(Status.Values);
            if (enabled.HasValue) effects[featureId] = enabled.Value;
            if (featureId == "disable_all") {
                foreach (var key in effects.Keys) effects[key] = false;
                foreach (var feature in Definition.Features.Where(feature => feature.Number != null)) values[feature.ChoiceValueKey!] = feature.Number!.Minimum.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            Status = Status with { Enabled = effects, Values = values }; return Task.CompletedTask;
        }
        public Task<TrainerStatus> ReadStatusAsync(GameInstallation installation) => Task.FromResult(Status);
        public Task<GameInstallation> DiscoverAsync(string? directory = null) => throw new NotSupportedException();
        public Task InstallAsync(GameInstallation installation, IProgress<string>? progress = null) => throw new NotSupportedException();
        public Task RemoveAsync(GameInstallation installation, IProgress<string>? progress = null) => throw new NotSupportedException();
        public Task LaunchAsync(GameInstallation installation) => throw new NotSupportedException();
    }
}

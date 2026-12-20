using System.IO;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HappyCheats.App;
using HappyCheats.Core;

namespace HappyCheats.App.Tests;

internal static class EldenRingUiChecks
{
    public static object Run(MainWindow main, string? artifacts)
    {
        var library = (ListBox)main.FindName("Library");
        var originalSelection = library.SelectedItem;
        var originalLanguage = Localization.Language;
        var originalTheme = ThemeManager.IsLight ? "light" : "dark";
        var originalWidth = main.Width;
        var originalHeight = main.Height;
        var busy = typeof(MainWindow).GetField("_busy", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var handoff = typeof(MainWindow).GetField("_updateHandoff", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var refresh = typeof(MainWindow).GetMethod("RefreshBindings", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var originalBusy = busy.GetValue(main);
        var originalHandoff = handoff.GetValue(main);
        var game = main.Games.Single(game => game.Id == "elden-ring");
        var gameIndex = main.Games.IndexOf(game);
        var definition = game.Module.Definition;
        var assertions = 0;
        void Check(bool condition, string message)
        {
            assertions++;
            if (!condition) throw new InvalidOperationException("Elden Ring UI: " + message);
        }
        Check(game.Module is EldenRingModule && game.Module is IFeatureValueModule && definition.AppId == "1245620",
            "the catalog must expose the Steam module and its value controls");
        string[] toggles = ["er_health", "er_fp", "er_stamina", "er_invulnerability", "er_free_fp", "er_free_stamina",
            "er_damage_protection", "er_consumables", "er_poise", "er_resist_poison", "er_resist_rot", "er_resist_bleed",
            "er_resist_deathblight", "er_resist_frost", "er_resist_sleep", "er_resist_madness"];
        string[] actions = ["er_restore", "er_heal_once", "er_fp_once", "er_stamina_once", "er_clear_buildup",
            "er_save_position", "er_teleport", "er_undo_teleport"];
        string[] numbers = ["er_runes", "er_add_runes", "er_speed", "er_vigor", "er_mind", "er_endurance",
            "er_strength", "er_dexterity", "er_intelligence", "er_faith", "er_arcane", "er_level"];
        Check(definition.Features.Where(f => f.IsToggle).Select(f => f.Id).Order().SequenceEqual(toggles.Order())
            && definition.Features.Where(f => !f.IsToggle && f.Number == null).Select(f => f.Id).Order().SequenceEqual(actions.Order())
            && definition.Features.Where(f => f.Number != null).Select(f => f.Id).Order().SequenceEqual(numbers.Order())
            && definition.Features.Count == 36, "expected 16 toggles, eight actions and 12 editors");
        Check(definition.Features.Take(4).Select(f => f.Id).SequenceEqual(new[] { "er_health", "er_fp", "er_stamina", "er_restore" })
            && definition.Features.Take(4).Select(f => f.Hotkey).SequenceEqual(new[] { "F1", "F2", "F3", "F4" })
            && definition.Features.Skip(4).All(feature => feature.Hotkey == ""),
            "new controls must not advertise unsupported shortcuts on existing clients");
        foreach (var id in numbers) {
            var editor = definition.Features.Single(f => f.Id == id);
            var (min, max) = id switch {
                "er_runes" => (0, 999_999_999), "er_add_runes" => (1, 999_999_999),
                "er_speed" => (50, 200), "er_level" => (1, 713), _ => (1, 99)
            };
            Check(!editor.IsToggle && !string.IsNullOrWhiteSpace(editor.ChoiceValueKey)
                && editor.Number is { Step: 1 } range && range.Minimum == min && range.Maximum == max
                && range.DefaultValue >= min && range.DefaultValue <= max, "incorrect editor metadata for " + id);
        }
        Check(definition.Features.Single(f => f.Id == "er_runes").ChoiceValueKey == "Runes / 卢恩"
            && definition.Features.Where(f => f.Number != null).Select(f => f.ChoiceValueKey).Distinct().Count() == numbers.Length,
            "editors must distinguish absolute runes, added runes and individual attribute values");
        static bool Bilingual(string label) => label.Any(char.IsAsciiLetter) && label.Any(character => character is >= '\u3400' and <= '\u9fff');
        Check(definition.Features.Skip(4).All(f => Bilingual(f.Name) && Bilingual(f.Description)),
            "every independently added control needs English and Chinese metadata");
        foreach (var uri in new[] { GameArtwork.IconUri(game.Id), GameArtwork.LogoUri(game.Id) }) {
            var image = BitmapFrame.Create(uri, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            Check(image.PixelWidth > 0 && image.PixelHeight > 0, "bundled artwork did not load");
        }

        var scope = new Civ6HotkeyScope(123, "elden-ring-fixture", false, EldenRing: true);
        foreach (var shift in new[] { false, true })
        foreach (var key in Enumerable.Range(0x70, 12)) {
            var router = new Civ6HotkeyRouter();
            if (shift) router.Process(0xA0, true, scope, 123);
            var decision = router.Process(key, true, scope, 123);
            var expected = !shift && (key <= 0x73 || key == 0x7B);
            Check(decision.Suppress == expected && decision.Request.HasValue == expected, "the hook intercepted an unmapped Elden Ring shortcut");
            Check(router.Process(key, false, scope, 123).Suppress == expected, "key-up suppression differs from key-down");
        }
        var request = new Civ6HotkeyRequest(123, "elden-ring-fixture", "F1");
        Check(request.Matches(scope, 123) && !request.Matches(scope, 456) && !request.Matches(scope with { SessionId = "changed" }, 123)
            && !request.Matches(scope with { Busy = true }, 123), "focus, session or busy guards failed");
        Check(!new Civ6HotkeyRequest(123, "elden-ring-fixture", "F5").Matches(scope, 123), "unmapped queued request survived the game scope");

        // Commands target this fixture only; the installed game is never launched or opened.
        var module = new FixtureModule(definition);
        var fixture = new GameItem(module) { Installation = module.Installation, Status = module.Status };
        var ready = module.Status;
        void Update(TrainerStatus status, bool working = false)
        {
            fixture.Status = module.Status = status;
            busy.SetValue(main, working); refresh.Invoke(main, null); main.UpdateLayout();
        }
        void Apply(string shortcut) => main.ApplyCivilizationShortcutAsync(shortcut).GetAwaiter().GetResult();
        main.Games[gameIndex] = fixture;
        try {
            library.SelectedItem = fixture;
            main.SetLanguage("en", persist: false);
            Update(ready);
            Check(main.InstallLabel == "Connect trainer" && main.RemoveLabel == "Disconnect trainer" && main.LaunchLabel == "Offline launch",
                "external trainer actions must have accurate labels");
            Check(!main.CanLaunch && main.CanRemove && main.InstallationLabel == "No game files installed", "running runtime connection was treated as file installation");
            Check(main.Features.All(feature => feature.CanUse), "ready features were disabled");
            Apply("F1"); Apply("F1"); Apply("F2"); Apply("F3"); Apply("F4");
            Check(module.Commands.SequenceEqual(new[] { "er_health=True", "er_health=False", "er_fp=True", "er_stamina=True", "er_restore=" }),
                "shortcuts routed incorrectly or failed to use confirmed toggle state");
            Update(module.Status with { Ready = false });
            Check(main.CanDisableAll && FeatureButtons(main).All(button => button.IsEnabled) && ClientEditors(main).All(input => input.IsEnabled),
                "gameplay readiness must not grey out client controls");
            Apply("F12");
            Check(module.Commands.Last() == "disable_all=" && module.Status.Enabled.Values.All(enabled => !enabled), "F12 failed to stop refill effects");
            foreach (var status in new[] { ready with { Connected = false, Ready = false }, ready }) {
                Update(status, working: status.Connected);
                var before = module.Commands.Count;
                Apply("F1"); Apply("F4"); Apply("F12");
                Check(FeatureButtons(main).All(button => button.IsEnabled) && ClientEditors(main).All(input => input.IsEnabled)
                    && module.Commands.Count == before,
                    "disconnected/busy controls must remain clickable while scoped shortcuts retain their guards");
            }
            Update(ready);
            handoff.SetValue(main, true);
            var commandCount = module.Commands.Count;
            Apply("F1"); Apply("F4"); Apply("F12");
            Check(module.Commands.Count == commandCount, "update handoff dispatched a command");
            handoff.SetValue(main, originalHandoff);
            Apply("F5"); Apply("Shift+F1");
            Check(module.Commands.Count == commandCount, "unmapped shortcut dispatched a command");
            fixture.Installation = module.Installation with { IsRunning = false };
            Update(ready with { Connected = false, Ready = false });
            Check(main.CanLaunch && !main.CanRemove, "offline launch/connection buttons ignored process status");
            fixture.Installation = fixture.Installation with { Compatible = false };
            Update(fixture.Status);
            Check(!main.CanLaunch && !main.CanInstall, "unsupported game build can launch/connect");
            Check(Descendants<Button>(main).All(button => button.IsEnabled), "an unsupported build greyed out a setup or trainer button");
            fixture.Installation = module.Installation;
            Update(ready);

            void Dispatch(Button button, string expected)
            {
                var count = module.Commands.Count;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(module.Commands.Count == count + 1 && module.Commands.Last() == expected,
                    "expected exactly one fixture command for " + expected);
            }
            var clientEditors = ClientEditors(main).ToDictionary(input => ((FeatureItem)input.DataContext).Definition.Id);
            Check(clientEditors.Keys.Order().SequenceEqual(numbers.Order()), "the client omitted a numeric editor");
            foreach (var button in FeatureButtons(main)) {
                var item = (FeatureItem)button.Tag;
                var id = item.Definition.Id;
                if (item.Definition.Number is { } range) {
                    var editor = clientEditors[id];
                    var before = module.Commands.Count;
                    foreach (var invalid in new[] { range.Minimum - 1, range.Maximum + 1, range.Minimum + 0.5m }) {
                        TypeValue(editor, invalid.ToString(CultureInfo.InvariantCulture));
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Check(module.Commands.Count == before && item.NumberErrorVisibility == Visibility.Visible,
                            "invalid input reached the module or lacked feedback for " + id);
                    }
                    var value = id == "er_runes" ? "123456" : (range.Maximum - 1).ToString(CultureInfo.InvariantCulture);
                    TypeValue(editor, value);
                    Dispatch(button, id + "=" + value);
                    Check(id == "er_add_runes" ? item.ConfirmedNumberVisibility == Visibility.Collapsed
                        : item.ConfirmedNumberLabel.EndsWith(value, StringComparison.Ordinal), "wrong confirmed value for " + id);
                }
                else if (item.Definition.IsToggle) {
                    Dispatch(button, id + "=True");
                    Dispatch(button, id + "=False");
                }
                else Dispatch(button, id + "=");
            }
            var formattedRunes = MainWindow.FormatValues(module.Status.Values, "elden-ring");
            Check(formattedRunes.Contains("Runes / 卢恩", StringComparison.Ordinal) && formattedRunes.Contains("123456", StringComparison.Ordinal)
                && !formattedRunes.Contains("er_", StringComparison.Ordinal), "the client exposed an internal editor key");
            CheckSharedMenu(main, fixture, main.Features.ToArray(), Check, Dispatch);
            Update(module.Status);
            typeof(MainWindow).GetMethod("SetMessage", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(main,
                new object[] { "Synthetic UI fixture; no game launched or attached. Gameplay remains unverified.", false });
            commandCount = module.Commands.Count;

            foreach (var language in new[] { "en", "zh" })
            foreach (var theme in new[] { "dark", "light" }) {
                main.SetLanguage(language, persist: false); main.SetTheme(theme, persist: false);
                main.Width = 1180; main.Height = 820;
                ((ScrollViewer)main.FindName("DetailScroll")).ScrollToTop(); main.UpdateLayout();
                if (language == "zh") {
                    Check(fixture.Name == "艾尔登法环" && main.Features.Where(feature => feature.Definition.Id is "er_health" or "er_fp" or "er_stamina" or "er_restore")
                        .All(feature => feature.Name != feature.Definition.Name && feature.Description != feature.Definition.Description),
                        "legacy Chinese names or descriptions are missing");
                    Check(main.Features.Skip(4).All(feature => Bilingual(feature.Name) && Bilingual(feature.Description)),
                        "new controls must carry bilingual metadata on frozen clients");
                    Check(fixture.HeroLine.Contains("离线", StringComparison.Ordinal) && fixture.HeroLine.Contains("不是无敌", StringComparison.Ordinal)
                        && fixture.HeroLine.Contains("尚待游戏内验证", StringComparison.Ordinal), "overview omitted scope or validation limits");
                    Check(main.LaunchLabel == "离线启动" && main.InstallLabel == "连接修改器" && main.RemoveLabel == "断开修改器", "Chinese action labels are missing");
                }
                else Check(main.Features.All(feature => feature.Name == feature.Definition.Name && feature.Description == feature.Definition.Description), "English labels differ from the module");
                Check(Localization.ValueLabel("er_stamina_value") == (language == "en" ? "Stamina" : "精力")
                    && Localization.ValueLabel("Stamina") == (language == "en" ? "Stamina" : "活力"),
                    "Elden Ring resource localization must preserve the existing Witcher stamina label");
                var resources = MainWindow.FormatValues(new Dictionary<string, string> { ["er_stamina_value"] = "30 / 90" });
                Check(resources.Contains(language == "en" ? "Stamina" : "精力", StringComparison.Ordinal)
                    && resources.Contains("30 / 90", StringComparison.Ordinal) && !resources.Contains("er_stamina_value", StringComparison.Ordinal),
                    "the game-specific stamina key must render as a translated resource label");
                var buttons = FeatureButtons(main);
                Check(buttons.Length == definition.Features.Count && buttons.All(button => button.IsEnabled),
                    "all clickable feature buttons must render");
                Check(ClientEditors(main).Length == numbers.Length && ClientEditors(main).All(editor => editor.IsEnabled
                    && editor.Text == Draft((FeatureItem)editor.DataContext)), "client refresh lost a shared numeric draft");
                if (artifacts != null) {
                    Capture(main, Path.Combine(artifacts, $"elden-ring-{theme}-{language}.png"));
                    ((ScrollViewer)main.FindName("DetailScroll")).ScrollToBottom(); main.UpdateLayout();
                    Capture(main, Path.Combine(artifacts, $"elden-ring-controls-{theme}-{language}.png"));
                    main.Width = 854; main.Height = 534; main.UpdateLayout();
                    ((ScrollViewer)main.FindName("DetailScroll")).ScrollToTop(); main.UpdateLayout();
                    Capture(main, Path.Combine(artifacts, $"elden-ring-handheld-{theme}-{language}.png"));
                    ((ScrollViewer)main.FindName("DetailScroll")).ScrollToBottom(); main.UpdateLayout();
                    Capture(main, Path.Combine(artifacts, $"elden-ring-handheld-controls-{theme}-{language}.png"));
                }
            }
            library.SelectedItem = main.Games.First(item => item.Id is not ("elden-ring" or "civilization-vi" or "civilization-vii"));
            Apply("F1"); Apply("F12");
            Check(module.Commands.Count == commandCount, "shortcut dispatched after leaving the game page");
        }
        finally {
            busy.SetValue(main, originalBusy); handoff.SetValue(main, originalHandoff);
            main.Width = originalWidth; main.Height = originalHeight;
            main.SetLanguage(originalLanguage, persist: false); main.SetTheme(originalTheme, persist: false);
            main.Games[gameIndex] = game; library.SelectedItem = originalSelection; refresh.Invoke(main, null);
        }
        return new { Screen = "elden-ring", Assertions = assertions, Controls = definition.Features.Count, ScopedShortcuts = true,
            OfflineLaunchGuards = true, EnglishAndChinese = true, LightAndDark = true, NoGameCommands = true,
            NumericRuneEditor = true, NumericEditors = numbers.Length, SharedMenuMetadata = true, RetainedDrafts = true };
    }

    private static Button[] FeatureButtons(DependencyObject root) => Descendants<Button>(root).Where(button => button.Tag is FeatureItem).ToArray();
    private static TextBox[] ClientEditors(MainWindow main) => Descendants<TextBox>(main)
        .Where(input => input.DataContext is FeatureItem { Definition.Number: not null }).ToArray();

    private static string Draft(FeatureItem feature) =>
        (feature.Definition.Number!.Minimum + 37).ToString(CultureInfo.InvariantCulture);

    private static void TypeValue(TextBox editor, string text)
    {
        editor.SetCurrentValue(TextBox.TextProperty, text);
        editor.GetBindingExpression(TextBox.TextProperty)!.UpdateSource();
    }

    private static void CheckSharedMenu(MainWindow main, GameItem game, FeatureItem[] features, Action<bool, string> check,
        Action<Button, string> dispatch)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var current = typeof(MainWindow).GetField("_gameOverlay", flags)!;
        var original = current.GetValue(main);
        var send = typeof(MainWindow).GetMethod("SendOverlayFeatureAsync", flags)!.CreateDelegate<Func<FeatureDefinition, Task>>(main);
        var overlay = new GameOverlay(send,
            _ => throw new InvalidOperationException("Elden Ring has no choice controls."), () => { }) { Left = -32000, Top = -32000 };
        try {
            current.SetValue(main, overlay);
            overlay.Refresh(game, features, false, true, "Synthetic menu fixture, no game connected");
            overlay.Show(); overlay.UpdateLayout();
            var buttons = FeatureButtons(overlay);
            check(buttons.Select(button => ((FeatureItem)button.Tag).Definition.Id)
                .SequenceEqual(features.Select(feature => feature.Definition.Id)), "shared menu omitted an Elden Ring control");
            TextBox[] Inputs() => Descendants<TextBox>(overlay).Where(input => input.Tag is FeatureItem).ToArray();
            var editors = Inputs();
            check(editors.Select(input => (FeatureItem)input.Tag).SequenceEqual(features.Where(f => f.Definition.Number != null)),
                "shared menu numeric controls differ from the client's editors");
            foreach (var editor in editors) TypeValue(editor, Draft((FeatureItem)editor.Tag));
            foreach (var unavailable in new[] { false, true }) {
                foreach (var feature in features) feature.Update(game.Status with { Ready = !unavailable }, !unavailable);
                overlay.Refresh(game, features, unavailable, true, "Synthetic refresh");
                overlay.UpdateLayout();
                check(editors.SequenceEqual(Inputs()) && buttons.SequenceEqual(FeatureButtons(overlay)), "menu refresh replaced controls");
                foreach (var editor in editors) {
                    var item = (FeatureItem)editor.Tag;
                    check(editor.IsEnabled && editor.Text == Draft(item) && item.NumberText == editor.Text,
                        "menu refresh lost the draft for " + item.Definition.Id);
                }
                check(buttons.All(button => button.IsEnabled), "menu status disabled an Elden Ring control");
            }
            foreach (var feature in features) feature.Update(game.Status, true);
            overlay.Refresh(game, features, false, true, "Ready for synthetic commands");
            foreach (var button in buttons) {
                var item = (FeatureItem)button.Tag;
                var id = item.Definition.Id;
                if (item.Definition.IsToggle) {
                    dispatch(button, id + "=True");
                    dispatch(button, id + "=False");
                }
                else dispatch(button, id + "=" + (item.Definition.Number == null ? "" : Draft(item)));
            }
        }
        finally { current.SetValue(main, original); overlay.Close(); }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++) {
            var child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) yield return match;
            foreach (var nested in Descendants<T>(child)) yield return nested;
        }
    }
    private static void Capture(MainWindow main, string path)
    {
        var content = (FrameworkElement)main.Content;
        var target = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth), (int)Math.Ceiling(content.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        target.Render(content);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(target));
        using var file = File.Create(path); encoder.Save(file);
    }
    private sealed class FixtureModule(GameDefinition definition) : IGameModule, IFeatureValueModule
    {
        public GameDefinition Definition { get; } = definition;
        public GameInstallation Installation { get; } = new("C:/EldenRingUiFixture", "fixture", true, false, true, true, "Fixture only");
        public TrainerStatus Status { get; set; } = new(true, true, "Fixture only", "elden-ring-ui-fixture",
            definition.Features.Where(feature => feature.IsToggle).ToDictionary(feature => feature.Id, _ => false),
            definition.Features.ToDictionary(feature => "available_" + feature.Id, _ => "true"));
        public List<string> Commands { get; } = new();
        public Task SendAsync(GameInstallation installation, TrainerStatus status, string featureId, bool? enabled = null)
        {
            Commands.Add(featureId + "=" + enabled);
            var effects = new Dictionary<string, bool>(Status.Enabled);
            if (enabled.HasValue) effects[featureId] = enabled.Value;
            if (featureId == "disable_all") foreach (var key in effects.Keys) effects[key] = false;
            Status = Status with { Enabled = effects };
            return Task.CompletedTask;
        }
        public Task<TrainerStatus> ReadStatusAsync(GameInstallation installation) => Task.FromResult(Status);
        public Task SetValueAsync(GameInstallation installation, TrainerStatus status, string featureId, decimal value)
        {
            var feature = Definition.Features.Single(f => f.Id == featureId && f.Number != null);
            var formatted = value.ToString(CultureInfo.InvariantCulture);
            Commands.Add(featureId + "=" + formatted);
            if (featureId != "er_add_runes")
                Status = Status with { Values = new Dictionary<string, string>(Status.Values) { [feature.ChoiceValueKey!] = formatted } };
            return Task.CompletedTask;
        }
        public Task<GameInstallation> DiscoverAsync(string? directory = null) => throw new NotSupportedException();
        public Task InstallAsync(GameInstallation installation, IProgress<string>? progress = null) => throw new NotSupportedException();
        public Task RemoveAsync(GameInstallation installation, IProgress<string>? progress = null) => throw new NotSupportedException();
        public Task LaunchAsync(GameInstallation installation) => throw new NotSupportedException();
    }
}

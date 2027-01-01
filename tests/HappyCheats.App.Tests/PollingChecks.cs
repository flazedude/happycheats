using HappyCheats.App;
using HappyCheats.Core;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

namespace HappyCheats.App.Tests;

internal static class PollingChecks
{
    internal static object Run(MainWindow window)
    {
        var checks = 0;
        void Check(bool ok, string reason)
        {
            checks++;
            if (!ok) throw new InvalidOperationException("Background polling: " + reason);
        }

        var playing = new GameInstallation("fixture", "1", true, true, true, true, "Installed");
        var status = new TrainerStatus(true, true, "Playing", "world-1",
            new Dictionary<string, bool> { ["toggle"] = true },
            new Dictionary<string, string> { ["resource"] = "42" });
        var same = status with
        {
            Enabled = new Dictionary<string, bool>(status.Enabled),
            Values = new Dictionary<string, string>(status.Values)
        };
        Check(MainWindow.SameStatus(status, same), "A new dictionary caused a full refresh.");
        foreach (var changed in new[]
        {
            same with { Connected = false }, same with { Ready = false }, same with { Message = "Loading" },
            same with { SessionId = "world-2" }, same with { LastCommand = "ack" },
            same with { Enabled = new Dictionary<string, bool> { ["toggle"] = false } },
            same with { Values = new Dictionary<string, string> { ["resource"] = "41" } },
            same with { Values = new Dictionary<string, string> { ["available_toggle"] = "false" } }
        }) Check(!MainWindow.SameStatus(status, changed), "A visible status change was lost.");

        int discoveries = 0;
        for (int tick = 10; tick <= 120; tick += 10)
            if (MainWindow.ShouldRediscover(tick, playing, status, 1, true)) discoveries++;
        Check(discoveries == 1, "Stable play must retain one full discovery per 120 polls.");
        Check(MainWindow.ShouldRediscover(10, playing, status, 0, true)
            && MainWindow.ShouldRediscover(10, playing, status, 2, true)
            && MainWindow.ShouldRediscover(10, playing, status, 1, false)
            && MainWindow.ShouldRediscover(10, playing, TrainerStatus.Offline(), 1, true)
            && MainWindow.ShouldRediscover(10, playing with { Compatible = false }, status, 1, true)
            && MainWindow.ShouldRediscover(10, playing with { IsRunning = false }, status, 1, true),
            "Missing, incompatible, stopped or ambiguous games must use normal discovery.");

        int rows = 0;
        foreach (var game in window.Games)
        foreach (var control in game.Module.Definition.Features)
        {
            var row = new FeatureItem(control, game.Id);
            var notices = 0;
            row.PropertyChanged += (_, _) => notices++;
            row.Update(status, true);
            notices = 0;
            row.Update(same with { Values = new Dictionary<string, string> { ["unrelated"] = "43" } },
                true, onlyIfChanged: true);
            Check(notices == 0, game.Id + " rewrote an untouched control.");
            row.Update(TrainerStatus.Offline(), true, onlyIfChanged: true);
            Check(notices == 1, game.Id + " failed to display disconnection.");
            row.Update(TrainerStatus.Offline(), true);
            Check(notices == 2, game.Id + " suppressed an explicit refresh.");
            if (control.IsToggle)
            {
                row.Update(TrainerStatus.Offline(), true, requestedOn: true, onlyIfChanged: true);
                row.Update(status with { Enabled = new Dictionary<string, bool> { [control.Id] = true } },
                    true, requestedOn: true, onlyIfChanged: true);
                Check(notices == 4, game.Id + " missed a pending or restored toggle.");
            }
            rows++;
        }
        Check(rows > 0, "No controls tested.");
        CheckActions(window, playing, status, Check);
        return new { Screen = "background-polling", Games = window.Games.Count, Rows = rows, Checks = checks };
    }

    private static void CheckActions(MainWindow window, GameInstallation installation, TrainerStatus status,
        Action<bool, string> check)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        var overlayField = typeof(MainWindow).GetField("_gameOverlay", hidden)!;
        var requestedField = typeof(MainWindow).GetField("_overlayRequested", hidden)!;
        var originalOverlay = overlayField.GetValue(window);
        var originalRequested = requestedField.GetValue(window);
        var originalGame = window.Selected?.Id;
        var module = new Fixture();
        var game = new GameItem(module) { Installation = installation, Status = status };
        game.Toggles.Observe(module.Definition.Features, status);
        var overlay = new GameOverlay(_ => Task.CompletedTask, _ => Task.CompletedTask, () => { });
        void Invoke(string name, object argument) =>
            ((Task)typeof(MainWindow).GetMethod(name, hidden)!.Invoke(window, [argument])!).GetAwaiter().GetResult();

        window.Games.Add(game);
        try
        {
            window.SelectGame(game.Id);
            var toggle = window.Features.Single(row => row.Definition.Id == "toggle");
            var number = window.Features.Single(row => row.Definition.Id == "number");
            var choice = window.Features.Single(row => row.Definition.Id == "choice");
            var numberNotices = 0;
            var choiceNotices = 0;
            number.NumberText = "7";
            number.PropertyChanged += (_, _) => numberNotices++;
            choice.PropertyChanged += (_, _) => choiceNotices++;
            void Sample(string value, string mode)
            {
                var sample = status with { Values = new Dictionary<string, string> { ["resource"] = value, ["mode"] = mode } };
                number.Update(sample, true, onlyIfChanged: true);
                choice.Update(sample, true, onlyIfChanged: true);
            }
            Sample("43", "a");
            Sample("44", "a");
            check(numberNotices == 2 && number.ConfirmedNumberLabel.EndsWith("44", StringComparison.Ordinal)
                && number.NumberText == "7", "A changed numeric reading was lost or overwrote the edit.");
            check(choiceNotices == 1 && choice.Choices[0].IsSelected, "A numeric reading rebound the unchanged choice.");
            Sample("44", "b");
            check(numberNotices == 2 && choiceNotices == 2 && !choice.Choices[0].IsSelected && choice.Choices[1].IsSelected,
                "A changed choice did not move the selection independently of the number.");
            number.Update(status with { Values = new Dictionary<string, string>() }, true, onlyIfChanged: true);
            check(number.ConfirmedNumberVisibility == Visibility.Collapsed && number.NumberText == "7",
                "A missing numeric reading left a stale confirmation.");

            // A native hotkey turns the effect off during an unrelated value command.
            // The following poll will be identical, so the command must reconcile it.
            module.Result = status with { Enabled = new Dictionary<string, bool>() };
            Invoke("SendNumberAsync", number);
            check(module.Writes == 1 && !game.Toggles.Requested("toggle") && toggle.ActionLabel == Localization.Text("turnOn"),
                "A command left a native Off displayed as pending restoration.");
            var warningNotified = false;
            game.PropertyChanged += (_, _) => warningNotified |= game.HasTrainerWarning;
            module.Result = TrainerStatus.Offline("Trainer session does not match this game build.");
            Invoke("SendChoiceAsync", choice.Choices[0]);
            check(module.Writes == 2 && warningNotified, "A command observed a version mismatch without notifying the Library.");

            // An invalid edit returns before RunOperationAsync. No heartbeat or
            // full refresh should be needed to display feedback in the menu.
            overlayField.SetValue(window, overlay);
            requestedField.SetValue(window, true);
            overlay.Refresh(game, window.Features, false, false, "");
            var message = (TextBlock)typeof(GameOverlay).GetField("status", hidden)!.GetValue(overlay)!;
            number.NumberText = "invalid";
            Invoke("SendNumberAsync", number);
            check(module.Writes == 2 && message.Visibility == Visibility.Visible && message.Text == window.Message
                && !string.IsNullOrWhiteSpace(number.NumberError), "Validation feedback waited for the next status change.");
            typeof(MainWindow).GetMethod("SetLocalizedMessage", hidden)!.Invoke(window, [new Func<string>(() => "Menu feedback")]);
            check(message.Text == "Menu feedback", "A localized message was lost while status was unchanged.");
        }
        finally
        {
            overlayField.SetValue(window, originalOverlay);
            requestedField.SetValue(window, originalRequested);
            overlay.Close();
            window.Games.Remove(game);
            if (originalGame != null) window.SelectGame(originalGame);
        }
    }

    private sealed class Fixture : IGameModule, IFeatureValueModule, IFeatureChoiceModule
    {
        internal TrainerStatus Result = TrainerStatus.Offline();
        internal int Writes;
        public GameDefinition Definition { get; } = new("polling-fixture", "Polling fixture", "", "", "", "",
            [new("toggle", "Toggle", "", "", true),
             new("number", "Number", "", "", ChoiceValueKey: "resource", Number: new(0, 100, 5)),
             new("choice", "Choice", "", "", Choices: [new("a", "A"), new("b", "B")], ChoiceValueKey: "mode")]);
        public Task<TrainerStatus> ReadStatusAsync(GameInstallation installation) => Task.FromResult(Result);
        public Task SetValueAsync(GameInstallation installation, TrainerStatus status, string featureId, decimal value)
        { Writes++; return Task.CompletedTask; }
        public Task SelectAsync(GameInstallation installation, TrainerStatus status, string featureId, string choice)
        { Writes++; return Task.CompletedTask; }
        public Task SendAsync(GameInstallation installation, TrainerStatus status, string featureId, bool? enabled = null) => throw new NotSupportedException();
        public Task<GameInstallation> DiscoverAsync(string? directory = null) => throw new NotSupportedException();
        public Task InstallAsync(GameInstallation installation, IProgress<string>? progress = null) => throw new NotSupportedException();
        public Task RemoveAsync(GameInstallation installation, IProgress<string>? progress = null) => throw new NotSupportedException();
        public Task LaunchAsync(GameInstallation installation) => throw new NotSupportedException();
    }
}

using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using HappyCheats.App;
using HappyCheats.Core;
using HappyCheats.Core.Cheats;
using HappyCheats.TestSupport;

namespace HappyCheats.App.Tests;
internal static class CheatUpdateUiChecks
{
    public static object Run(MainWindow main, string? artifacts = null)
    {
        var checks=0;
        var originalContext=SynchronizationContext.Current;
        var originalSelection=((ListBox)main.FindName("Library")).SelectedItem;
        void Check(bool condition,string message) { checks++; if (!condition) throw new Exception("Cheat update UI: "+message); }
        var update=(Button)main.FindName("CheatUpdatesButton");
        Check(update.IsEnabled && Grid.GetColumn(update)==3 && update.ActualHeight>=44,"Library update button is missing, disabled or not beside Sort");
        CheckWarnings(main, update, Check, artifacts);
        CheckFiltering(main, Check);
        CheckUpdateAll(main, Check, artifacts);
        CheckBadge(main, update, Check, artifacts);
        CheckNewTrainers(main, Check);
        main.SetLanguage("en",false);
        using var fixture=new CheatFixture();
        var gate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var bodyGate=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var http=new HttpClient(new Handler(fixture,gate.Task,bodyGate.Task));
        var gameRoot=Path.Combine(fixture.Root,"game"); Directory.CreateDirectory(gameRoot);
        File.WriteAllText(Path.Combine(gameRoot, "FutureGame.exe"), "synthetic executable");
        var oldModule=new WorkflowGame(gameRoot);
        var oldGame=new GameItem(oldModule){Installation=oldModule.DiscoverAsync().Result,LoadedCheatVersion="0.9.0"};
        main.Games.Add(oldGame);
        var other=main.Games.First(); var otherModule=other.Module;
        var window=new CheatUpdateWindow(fixture.Configuration,fixture.Store,new Dictionary<string,string>(),() => main.Games,null,false,
            (release,download,progress)=>main.ApplyCheatUpdateAsync(fixture.Store,release,download,progress),CancellationToken.None,http)
            {ShowActivated=false,ShowInTaskbar=false,Owner=main,WindowStartupLocation=WindowStartupLocation.Manual,Left=-32000,Top=-32000};
        try
        {
            window.FocusGame("future-game", "Synthetic runtime mismatch");
            window.Show(); window.UpdateLayout();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(main.Dispatcher));
            var check=window.CheckAsync(); Pump(()=>check.IsCompleted); check.GetAwaiter().GetResult();
            Check(window.Rows.Count==1,"catalog check failed: "+window.Error);
            Check(window.FocusReason == "Synthetic runtime mismatch" && window.WindowTitle.Contains("Future Game"), "game warning context was lost");
            window.FocusGame(null); Check(window.Rows.Count == 1, "all-games view included games without updates");
            window.FocusGame("future-game");
            var row=window.Rows.Single(); Check(row.IsUpdate && row.Id=="future-game","a new game from the signed catalog is missing");
            var version=UpdateLauncher.CurrentVersion;
            var install=window.InstallAsync(row); Pump(()=>!install.IsCompleted);
            Pump(()=>window.Status.Contains("Connecting") || window.Status.Contains("正在连接"));
            window.UpdateLayout();
            Check(window.IsWorking && window.IsIndeterminate && ((ProgressBar)window.FindName("CheatProgressBar")).IsVisible,"connection wait has no visible activity");
            Check(window.ActivityLog.Contains("Future Game"),"operation log lacks the game being updated");
            Check(((Button)window.FindName("CheckCheatsButton")).IsEnabled,"busy controls became disabled");
            Check(window.FindName("ReloadCheatsButton")==null,"manual reload step is still exposed");
            var repeat=window.CheckAsync(); Pump(()=>repeat.IsCompleted); Check(window.Error.Length>0,"busy click was silently ignored");
            Check(main.IsEnabled && update.IsEnabled,"module download blocked the trainer window");
            var elapsed=window.ProgressDetails;
            Pump(()=>window.ProgressDetails!=elapsed);
            window.Close(); Check(!window.IsVisible && !install.IsCompleted,"closing progress canceled an active update");
            window.Show();
            gate.SetResult(); Pump(()=>window.ProgressPercent>0 && window.ProgressPercent<100);
            Check(!window.IsIndeterminate && (window.ProgressDetails.Contains("MB") || window.ProgressDetails.Contains("KB")),"download has no byte count or determinate progress");
            if(artifacts!=null) Capture(window,artifacts,"cheat-update-progress-en.png");
            bodyGate.SetResult(); Pump(()=>install.IsCompleted); install.GetAwaiter().GetResult();
            var completedStatus=window.Status;
            var drained=false;window.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle,new Action(()=>drained=true));Pump(()=>drained);
            Check(!window.IsWorking && !window.IsIndeterminate && window.Status==completedStatus,"late progress replaced the final outcome");
            Check(window.ActivityLog.Contains("SHA-256") && (window.ActivityLog.Contains("Verifying the installed") || window.ActivityLog.Contains("验证已安装")),"verification/install stages are missing from the log");
            Check(window.ActivityLog.Contains("Synthetic installer copied trainer files."),"installer output did not reach the update window");
            Check(window.Rows.Count==0 && UpdateLauncher.CurrentVersion==version,"completed update stayed listed or changed client version");
            var installedFile=Path.Combine(gameRoot,"installed-trainer.txt");
            Check(File.ReadAllText(installedFile)=="synthetic payload","Update did not copy the trainer into the game");
            var activeGame=main.Games.Single(x=>x.Id=="future-game");
            Check(!ReferenceEquals(activeGame.Module,oldModule) && activeGame.LoadedCheatVersion=="1.0.0","Update did not load the new module automatically");
            Check(ReferenceEquals(other.Module,otherModule),"Update replaced an unrelated module");
            Check(window.Status.Contains("1.0.0") && window.Error.Length==0,"success did not show a completed installation");
            ((ListBox)main.FindName("Library")).SelectedItem=activeGame;
            File.WriteAllText(installedFile,"outdated game trainer");
            var repair=window.InstallAsync(row); Pump(()=>repair.IsCompleted);
            Check(File.ReadAllText(installedFile)=="synthetic payload","healthy cache made repair skip installation into the game");
            Check(((ListBox)main.FindName("Library")).SelectedItem is GameItem { Id: "future-game" } && main.Features.Count==3,
                "updating the selected game lost its selection or shared controls");
            var payload=Directory.GetFiles(fixture.Store.Root,"fixture.txt",SearchOption.AllDirectories).Single();
            File.WriteAllText(payload,"damaged cached payload"); File.Delete(installedFile);
            repair=window.InstallAsync(row); Pump(()=>repair.IsCompleted);
            Check(window.Error.Length==0 && File.ReadAllText(installedFile)=="synthetic payload","one click did not repair cache, reload and install together");
            Check(Directory.Exists(Path.Combine(fixture.Store.Root,"recovery")),"damaged cache was not retained for recovery");
            File.WriteAllText(Path.Combine(gameRoot,"simulate-running"),"");
            repair=window.InstallAsync(row); Pump(()=>repair.IsCompleted);
            Check(window.Error.Contains("Close") || window.Error.Contains("关闭"),"running game did not get an actionable Update error");
            File.Delete(Path.Combine(gameRoot,"simulate-running"));
            File.WriteAllText(Path.Combine(gameRoot,"simulate-install-error"),"");
            repair=window.InstallAsync(row); Pump(()=>repair.IsCompleted);
            Check(window.Error.Contains("Synthetic installation failed") && window.Rows.Single().PendingSetup,"failed installation was silently reported ready");
            Check(window.ActivityLog.Contains("Synthetic installation failed") && !window.IsWorking,"failure was missing from the log or progress remained active");
            File.Delete(Path.Combine(gameRoot,"simulate-install-error"));
            repair=window.InstallAsync(window.Rows.Single()); Pump(()=>repair.IsCompleted);
            Check(window.Error.Length==0 && window.Rows.Count==0,"Update retry did not finish installation or clear the row");
            window.FocusGame(null);
            File.WriteAllText(Path.Combine(gameRoot,"simulate-install-error"),"");
            repair=window.InstallAsync(row); Pump(()=>repair.IsCompleted);
            File.Delete(Path.Combine(gameRoot,"simulate-install-error"));
            File.Delete(installedFile);
            var batch=window.UpdateAllAsync(); Pump(()=>batch.IsCompleted);
            Check(window.Error.Length==0 && window.Rows.Count==0 && File.ReadAllText(installedFile)=="synthetic payload",
                "Update All did not finish setup through the game's installer");
            window.FocusGame("future-game");
            var recheck=window.CheckAsync(); Pump(()=>recheck.IsCompleted);
            Check((window.Status.Contains("No new trainers") || window.Status.Contains("暂无新修改器")) && window.Rows.Count == 0, "current game wrongly claimed a newer trainer");
            var module=fixture.Store.Load([],new Dictionary<string,string>(),version,e=>throw new Exception(e)).Single();
            var game=new GameItem(module); var features=module.Definition.Features.Select(x=>new FeatureItem(x)).ToArray();
            var overlay=new GameOverlay(_=>Task.CompletedTask,_=>Task.CompletedTask,()=>{});
            try
            {
                var installation=module.DiscoverAsync().GetAwaiter().GetResult(); game.Status=module.ReadStatusAsync(installation).GetAwaiter().GetResult();
                foreach(var feature in features) feature.Update(game.Status,true);
                overlay.Refresh(game,features,false,true,"Synthetic downloaded game");
                Check(overlay.CurrentGameId=="future-game","downloaded module did not use the shared overlay");
            }
            finally { overlay.Close(); }
            foreach(var language in new[]{"en","zh"})
            {
                main.SetLanguage(language,false); window.RefreshLanguage(); window.UpdateLayout();
                var localizedInstall=window.InstallAsync(row); Pump(()=>localizedInstall.IsCompleted); window.UpdateLayout();
                Check(window.WindowTitle.Length>0 && window.Rows.Count==0,"localized update window retained a completed update");
                Check(window.Status.Contains(language=="en" ? "Ready to play" : "准备就绪"),"localized installation completion is missing");
                Check(window.LogLabel==(language=="en"?"Update log":"更新日志") && window.CopyLogLabel==(language=="en"?"Copy log":"复制日志"),"progress log controls are not localized");
                if(artifacts!=null)
                {
                    var bitmap=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);
                    bitmap.Render(window); var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file=File.Create(Path.Combine(artifacts,$"one-click-update-{language}.png")); encoder.Save(file);
                }
            }
            return new {suite="individual-cheat-updates",assertions=checks,validation="Signed synthetic packages and WPF; no game or physical controller"};
        }
        finally
        {
            gate.TrySetResult(); bodyGate.TrySetResult(); window.Close();
            ((ListBox)main.FindName("Library")).SelectedItem=originalSelection;
            var game=main.Games.SingleOrDefault(x=>x.Id=="future-game");
            if(game!=null){HappyCheats.Core.Cheats.CheatStore.ReleaseModule(game.Module);main.Games.Remove(game);}
            SynchronizationContext.SetSynchronizationContext(originalContext);
        }
    }
    private static void CheckWarnings(MainWindow main, Button update, Action<bool,string> check, string? artifacts)
    {
        var showActivated = main.ShowActivated;
        var game = main.Games.First();
        var installation = game.Installation; var status = game.Status;
        var loaded = game.LoadedCheatVersion; var downloaded = game.DownloadedCheatVersion; var available = game.AvailableCheatVersion;
        var library = (ListBox)main.FindName("Library"); var selected = library.SelectedItem;
        try
        {
            // These are foreground button clicks, including reopening an activated window.
            // WPF rejects Show() for a maximized window with ShowActivated=false.
            main.ShowActivated = true;
            game.Installation = new("synthetic", "123", true, true, false, true, "Compatible build");
            game.Status = TrainerStatus.Offline();
            game.LoadedCheatVersion = game.DownloadedCheatVersion = game.AvailableCheatVersion = "1.0.0";
            check(!game.HasTrainerWarning, "ordinary offline game has a mismatch warning");
            game.AvailableCheatVersion = "0.9.0";
            check(!game.HasTrainerWarning, "an older catalog caused a false update warning");
            game.Installation = game.Installation with { Compatible = false, Message = "Unsupported game build" };
            check(game.HasTrainerWarning && game.TrainerWarningReason.Contains("Unsupported"), "unsupported build did not explain its warning");
            game.Installation = game.Installation with { Compatible = true };
            foreach (var message in new[] { "Trainer update required · installed files differ from module 0.4.0",
                "The Blood of Dawnwalker trainer update required. Installed files differ from the current module.",
                "Stardew Valley trainer update required. Installed mod files differ from this module." })
            {
                game.Installation = game.Installation with { Message = message };
                check(game.HasTrainerWarning && game.TrainerWarningReason == Localization.Message(message), "installed payload mismatch was missed");
            }
            game.Installation = game.Installation with { Message = "Compatible build" };
            foreach (var message in new[] {"Restart the game to load the current trainer module.", "Restart The Blood of Dawnwalker to load the current trainer module.",
                "Project Hospital trainer version 0.0.1 does not match 0.1.0. Close the game and choose Install / update.",
                "Invalid Civilization VI trainer status schema or runtime version.", "Restart Stardew Valley with the current HappyCheats SMAPI mod.",
                "Crimson Desert trainer identity or heartbeat is invalid. Reconnect or restart the game.",
                "Restart Red Dead Redemption 2 to load the current Story Mode trainer module.",
                "Invalid Witcher 3 trainer status. Restart after installing the current trainer."})
            {
                game.Status = TrainerStatus.Offline(message);
                check(game.HasTrainerWarning, "runtime mismatch omitted: " + message);
            }
            game.Status = TrainerStatus.Offline("Waiting for a fresh trainer heartbeat.");
            check(!game.HasTrainerWarning, "an ordinary stale heartbeat was reported as a version mismatch");
            game.AvailableCheatVersion = "1.1.0";
            check(game.HasCheatUpdate && game.HasTrainerWarning, "newer signed package is not flagged");
            game.DownloadedCheatVersion = "1.1.0";
            check(game.NeedsCheatReload && game.HasTrainerWarning, "download cleared a warning before library reload");
            game.LoadedCheatVersion = "1.1.0";
            check(!game.HasTrainerWarning, "warning did not clear after loading the current compatible package");
            game.Status = TrainerStatus.Offline("Restart the game to load the current trainer module."); game.Changed();
            library.ScrollIntoView(game); main.UpdateLayout();
            var button = Descendants(library).OfType<Button>().Single(x => x.Name == "TrainerWarningButton" && ReferenceEquals(x.Tag, game));
            foreach (var theme in new[] {"dark", "light"})
            foreach (var language in new[] {"en", "zh"})
            {
                main.SetTheme(theme, false); main.SetLanguage(language, false); main.UpdateLayout();
                library.ScrollIntoView(game); main.UpdateLayout();
                button = Descendants(library).OfType<Button>().Single(x => x.Name == "TrainerWarningButton" && ReferenceEquals(x.Tag, game));
                check(button.IsVisible && button.IsEnabled && button.ActualHeight >= 44 && button.Content.ToString() == "!", "warning is hidden, disabled or too small");
                check(((SolidColorBrush)button.Background).Color == Color.FromRgb(197,47,61) && game.TrainerWarningHint.Contains(game.Name), "warning lacks red styling or per-game accessible context");
                if (artifacts != null)
                {
                    var bitmap = new RenderTargetBitmap((int)main.ActualWidth, (int)main.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(main);
                    var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file = File.Create(Path.Combine(artifacts, $"trainer-warning-{theme}-{language}.png")); encoder.Save(file);
                }
            }
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var window = main.OwnedWindows.OfType<CheatUpdateWindow>().Single();
            try
            {
                check(window.Rows.Count == 0 && window.FocusReason.Length > 0, "warning lost its diagnostic context or listed an unchecked update");
                check(((Button)window.FindName("CheckCheatsButton")).IsEnabled && window.Error.Length > 0, "isolated check did not provide a clickable actionable error");
                check(ReferenceEquals(library.SelectedItem, selected), "warning changed the active trainer session");
                update.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                check(window.Rows.Count == 0 && window.FocusReason.Length == 0, "Library Update listed unchecked games or retained a game-specific warning");
            }
            finally { window.Close(); }
        }
        finally
        {
            main.ShowActivated = showActivated;
            game.Installation = installation; game.Status = status;
            game.LoadedCheatVersion = loaded; game.DownloadedCheatVersion = downloaded; game.AvailableCheatVersion = available; game.Changed();
        }
    }
    private static void CheckFiltering(MainWindow main, Action<bool,string> check)
    {
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(main.Dispatcher));
        using var fixture = new CheatFixture();
        using var http = new HttpClient(new Handler(fixture, Task.CompletedTask));
        var directory = Path.Combine(fixture.Root, "game"); Directory.CreateDirectory(directory);
        var executable = Path.Combine(directory, "FutureGame.exe"); File.WriteAllText(executable, "synthetic executable");
        var module = new WorkflowGame(directory);
        var game = new GameItem(module) { Installation = module.DiscoverAsync().Result, LoadedCheatVersion = "0.9.0" };
        var games = new List<GameItem> { game };
        var bundled = new Dictionary<string,string> { [game.Id] = "0.9.0" };
        var window = new CheatUpdateWindow(fixture.Configuration, fixture.Store, bundled, () => games, null, false,
            (_, _) => throw new Exception("Filtering must never install a package"), CancellationToken.None, http);
        try
        {
            var task = window.CheckAsync(); Pump(() => task.IsCompleted);
            check(window.Error.Length == 0 && window.Rows.Single().IsUpdate, "installed game with older trainer was hidden: " + window.Error);
            var offered = window.Rows.Single();
            bundled[game.Id] = "1.0.0"; window.FocusGame(null);
            check(window.Rows.Count == 0, "latest bundled package appeared as an update");
            bundled[game.Id] = "1.1.0"; window.FocusGame(game.Id);
            check(window.Rows.Count == 0, "older catalog package appeared in focused updates");
            bundled[game.Id] = "0.9.0"; game.LoadedCheatVersion = "1.0.0"; window.FocusGame(null);
            check(window.Rows.Count == 0, "latest loaded module appeared as an update");
            game.LoadedCheatVersion = "0.9.0";
            game.Installation = game.Installation! with { IsInstalled = false }; window.FocusGame(null);
            check(window.Rows.Count == 0, "uninstalled game appeared as an update");
            game.AvailableCheatVersion = game.DownloadedCheatVersion = "1.0.0";
            check(!game.HasCheatUpdate && !game.NeedsCheatReload, "uninstalled game retained a package update warning");
            game.Installation = module.DiscoverAsync().Result;
            File.Delete(executable); window.FocusGame(null);
            check(window.Rows.Count == 0, "game with a missing executable appeared as an update");
            task = window.InstallAsync(offered); Pump(() => task.IsCompleted);
            check(window.Error.Contains("Game installation not found") || window.Error.Contains("未找到游戏安装目录"), "stale update click did not check the game before downloading");
            Directory.Delete(directory); window.FocusGame(null);
            check(window.Rows.Count == 0, "stale discovery for a deleted game folder appeared as an update");
            Directory.CreateDirectory(directory);
            File.WriteAllText(executable, "synthetic executable");
            games.Clear(); window.FocusGame(null);
            check(window.Rows.Count == 1 && window.Rows.Single().ActionLabel == Localization.Choose("Add trainer", "添加修改器"), "catalog-only game could not be added");
            games.Add(game); game.DownloadedCheatVersion = null;
            task = fixture.Install(); Pump(() => task.IsCompleted); task.GetAwaiter().GetResult(); window.FocusGame(null);
            check(window.Rows.Count == 0, "latest downloaded package appeared as a new update");
            game.DownloadedCheatVersion = "1.0.0"; window.FocusGame(null);
            check(window.Rows.Single().PendingSetup && !window.Rows.Single().IsUpdate, "unfinished downloaded update could not be retried");
            game.LoadedCheatVersion = "1.0.0"; window.FocusGame(null);
            check(window.Rows.Count == 0, "completed downloaded update stayed listed");
            task = window.UpdateAllAsync(); Pump(() => task.IsCompleted);
            check(window.Error.Length == 0 && window.Status.Length > 0 && !window.IsWorking, "empty Update All did not finish cleanly");
            foreach (var language in new[] { "en", "zh" })
            {
                main.SetLanguage(language, false);
                task = window.CheckAsync(); Pump(() => task.IsCompleted);
                check(window.Rows.Count == 0 && window.Status.Contains(language == "en" ? "No new trainers" : "暂无新修改器"), "localized empty state is missing");
            }
        }
        finally { window.Close(); SynchronizationContext.SetSynchronizationContext(context); }
    }

    private static void CheckUpdateAll(MainWindow main, Action<bool, string> check, string? artifacts)
    {
        using var fixture = new CheatFixture();
        using var http = new HttpClient(new Handler(fixture, Task.CompletedTask));
        using var lifetime = new CancellationTokenSource();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = new List<string>();
        var checks = 0;
        CheatRelease Entry(string id, string name) => fixture.Release with
        {
            Id = id, Name = name, PackageUrl = fixture.Release.PackageUrl.Replace("future-game", id)
        };
        var second = Entry("voyage", "Voyage");
        var proof = CheatSigning.Sign(new CheatCatalog { Revision = 1, Games = [second, Entry("new-game", "New Game"), fixture.Release] },
            fixture.Key.ExportPkcs8PrivateKeyPem());
        var catalog = CheatSigning.Verify(proof, fixture.Configuration.PublicKeyPem, fixture.Configuration.Channel);
        File.WriteAllText(Path.Combine(fixture.Root, "FutureGame.exe"), "fixture");
        GameItem Existing(CheatRelease release)
        {
            var module = new WorkflowGame(fixture.Root, release.Id, release.Name);
            return new GameItem(module) { Installation = module.DiscoverAsync().Result, LoadedCheatVersion = "0.9.0" };
        }
        var games = new[] { Existing(fixture.Release), Existing(second) };
        var bundled = games.ToDictionary(game => game.Id, _ => "0.9.0");
        var cancel = false;
        var window = new CheatUpdateWindow(fixture.Configuration, fixture.Store, bundled, () => games, null, false,
            async (release, download, progress) =>
            {
                calls.Add(release.Id);
                progress("Checking game files");
                await gate.Task;
                var game = games.Single(g => g.Id == release.Id);
                if (cancel) lifetime.Cancel();
                else if (release.Id == fixture.Release.Id)
                {
                    await download();
                    game.DownloadedCheatVersion = release.Version;
                    if (calls.Count == 1) throw new IOException("Synthetic setup failed");
                }
                game.LoadedCheatVersion = release.Version;
                return $"{release.Name} installed";
            }, lifetime.Token, http, () => { checks++; return Task.FromResult(new CheatUpdateCheck(catalog, proof, [])); })
            { ShowActivated = false, ShowInTaskbar = false, Owner = main, WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000 };
        var context = SynchronizationContext.Current;
        var language = Localization.Language;
        try
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(main.Dispatcher));
            window.Show();
            var button = (Button)window.FindName("UpdateAllButton");
            window.FocusGame(second.Id); window.UpdateLayout();
            check(button.Visibility == Visibility.Collapsed, "focused view exposed Update All");
            window.FocusGame(null);
            foreach (var lang in new[] { "zh", "en" })
            {
                main.SetLanguage(lang, false); window.RefreshLanguage();
                var scan = window.CheckAsync(); Pump(() => scan.IsCompleted); window.UpdateLayout();
                check(window.Rows.Count == 3, "batch fixture missing trainers: " + window.Error);
                check(button.IsVisible && button.IsEnabled && button.ActualHeight >= 44 && Equals(button.Content, lang == "en" ? "Update All" : "全部更新"),
                    "Update All is missing, too small or not localized");
                if (artifacts != null) Capture(window, artifacts, $"update-all-{lang}.png");
            }
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(window.IsWorking && button.IsEnabled && window.Status.Contains("1/2") && window.Status.Contains(fixture.Release.Name),
                "Update All did not show current trainer and progress");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(window.Error.Length > 0 && calls.SequenceEqual([fixture.Release.Id]), "overlapping updates or silent busy click");
            gate.SetResult(); Pump(() => !window.IsWorking);
            check(calls.SequenceEqual([fixture.Release.Id, second.Id]) && window.Error.Contains("Synthetic setup failed")
                && window.ActivityLog.Contains("Synthetic setup failed") && window.Status.Contains("1/2")
                && window.ActivityLog.Contains(window.Status), "partial failure lost its error, summary or subsequent update");
            check(window.Rows.Count == 2 && window.Rows.Single(r => r.Id == fixture.Release.Id) is { PendingSetup: true, IsUpdate: false },
                "failed setup was not left retryable");
            var task = window.UpdateAllAsync(); Pump(() => task.IsCompleted);
            check(calls.Count == 3 && calls.Last() == fixture.Release.Id && window.Error.Length == 0 && window.Rows.Single().NewTrainer,
                "Update All did not retry only the unfinished setup: " + window.Error);
            task = window.UpdateAllAsync(); Pump(() => task.IsCompleted);
            check(calls.Count == 3 && checks == 2 && window.Rows.Single().NewTrainer, "Update All added an unrequested trainer or rechecked the catalog");

            foreach (var game in games) game.LoadedCheatVersion = "0.9.0";
            window.FocusGame(null); cancel = true;
            task = window.UpdateAllAsync(); Pump(() => task.IsCompleted);
            check(calls.Count == 4 && lifetime.IsCancellationRequested && !window.IsWorking, "shutdown did not stop the batch between trainers");
        }
        finally
        {
            lifetime.Cancel(); gate.TrySetResult(); window.Close(); main.SetLanguage(language, false);
            SynchronizationContext.SetSynchronizationContext(context);
        }
    }

    private static CheatCatalog VerifiedCatalog(CheatFixture fixture) =>
        CheatSigning.Verify(fixture.Proof(), fixture.Configuration.PublicKeyPem, fixture.Configuration.Channel);

    private static void CheckBadge(MainWindow main, Button update, Action<bool,string> check, string? artifacts)
    {
        using var fixture = new CheatFixture();
        var badge = (Border)main.FindName("CheatUpdateBadge");
        var text = (TextBlock)main.FindName("CheatUpdateBadgeText");
        var width = main.Width;
        var theme = ThemeManager.IsLight ? "light" : "dark";
        var language = Localization.Language;
        long revision = 0;
        void Present(int count)
        {
            var entries = Enumerable.Range(1, count).Select(index => fixture.Release with
            {
                Id = $"future-game-{index}",
                PackageUrl = fixture.Release.PackageUrl.Replace("future-game", $"future-game-{index}")
            }).ToArray();
            var proof = CheatSigning.Sign(new CheatCatalog { Revision = ++revision, Games = entries }, fixture.Key.ExportPkcs8PrivateKeyPem());
            main.ApplyCheatCatalog(CheatSigning.Verify(proof, fixture.Configuration.PublicKeyPem, fixture.Configuration.Channel));
            main.UpdateLayout();
            check(main.CheatUpdateCount == count && badge.IsVisible == (count > 0), $"badge visibility or count is wrong for {count} new trainers");
            if (count == 0) return;
            check(text.Text == (count > 99 ? "99+" : count.ToString()), "incorrect badge text");
            check(main.CheatUpdateHint.Contains(count.ToString()) && Equals(update.ToolTip, main.CheatUpdateHint)
                && AutomationProperties.GetName(update) == main.CheatUpdateHint, "Update lacks the full accessible count");
        }
        try
        {
            check(main.CheatUpdateCount == 0 && badge.Visibility == Visibility.Collapsed, "badge appeared before a signed catalog check");
            Present(0);
            foreach (var (size, color, lang) in new[] { (1180, "dark", "en"), (800, "light", "zh") })
            {
                main.Width = size;
                main.SetTheme(color, false);
                main.SetLanguage(lang, false);
                main.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                main.UpdateLayout();
                var buttonWidth = update.ActualWidth;
                Present(1);
                check(main.CheatUpdateHint.Contains(lang == "en" ? "trainer" : "修改器", StringComparison.OrdinalIgnoreCase), "Update hint did not change language");
                check(badge.Background is SolidColorBrush red && red.Color.R > red.Color.G && red.Color.R > red.Color.B,
                    "Update badge is not red");
                if (artifacts != null) Capture(main, artifacts, $"trainer-badge-{color}-{lang}.png");
                Present(2);
                Present(100);
                var bounds = badge.TransformToVisual(update).TransformBounds(new Rect(badge.RenderSize));
                check(bounds.IntersectsWith(new Rect(update.RenderSize)) && !badge.IsHitTestVisible && update.IsEnabled
                    && update.ActualWidth == buttonWidth && update.ActualHeight >= 44, "badge moved, blocked or resized Library Update");
                check(text.ActualWidth > 0 && text.ActualWidth <= badge.ActualWidth, "large badge count does not fit");
                Present(0);
            }
        }
        finally
        {
            main.ApplyCheatCatalog(null);
            main.Width = width;
            main.SetTheme(theme, false);
            main.SetLanguage(language, false);
            main.UpdateLayout();
        }
    }

    private static void CheckNewTrainers(MainWindow main, Action<bool,string> check)
    {
        var context=SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(main.Dispatcher));
        try
        {
            foreach(var scenario in new[]{"success","simulate-missing","simulate-running","simulate-install-error"})
            {
                var icon = Swatch(Colors.OrangeRed);
                var logo = Swatch(Colors.SteelBlue);
                using var fixture = new CheatFixture(Png(icon), Png(logo));
                using var http=new HttpClient(new Handler(fixture,Task.CompletedTask));
                var root=Path.Combine(fixture.Root,"game");Directory.CreateDirectory(root);File.WriteAllText(Path.Combine(root,"FutureGame.exe"),"fixture");
                if(scenario!="success")File.WriteAllText(Path.Combine(root,scenario),"");
                check(main.Games.All(x=>x.Id!="future-game"),"new trainer test began with a Library placeholder");
                var unrelated=main.Games.First().Module;
                CheatUpdateWindow Create()=>new(fixture.Configuration,fixture.Store,new Dictionary<string,string>(),()=>main.Games,null,false,
                    (release,download,progress)=>main.ApplyCheatUpdateAsync(fixture.Store,release,download,progress),CancellationToken.None,http);
                var window=Create();
                try
                {
                    main.ApplyCheatCatalog(VerifiedCatalog(fixture));
                    check(main.CheatUpdateCount == 1, "catalog-only trainer was missing from the badge");
                    var task=window.CheckAsync();Pump(()=>task.IsCompleted);
                    check(window.Rows.Count==1 && window.Error.Length==0,"unknown signed trainer was filtered out");
                    check(main.CheatUpdateCount == 1, "checking the available trainer dismissed the badge");
                    var row=window.Rows.Single();
                    check(row.InstalledVersion==null && row.ActionLabel==Localization.Choose("Add trainer","添加修改器"),"new trainer is mislabeled as an update");
                    foreach(var language in new[]{"en","zh"}) {
                        main.SetLanguage(language,false);window.RefreshLanguage();
                        check(window.Rows.Single().ActionLabel==(language=="en"?"Add trainer":"添加修改器"),"new trainer action is not localized");
                    }
                    window.FocusGame("future-game");check(window.WindowTitle.Contains("Future Game"),"new trainer lacks its catalog title");
                    task=window.InstallAsync(row);Pump(()=>task.IsCompleted);
                    check(main.Games.Count(x=>x.Id=="future-game")==1,"new trainer was not added exactly once");
                    check(main.CheatUpdateCount == 0, "already added trainer still contributed to the badge during " + scenario);
                    var addedGame = main.Games.Single(x => x.Id == "future-game");
                    check(ArtworkChecks.Matches(addedGame.Icon, icon) && ArtworkChecks.Matches(addedGame.Logo, logo),
                        $"new trainer artwork was lost during {scenario}");
                    check(ReferenceEquals(main.Games.First().Module,unrelated),"adding a trainer changed an unrelated module");
                    if(scenario!="success")
                    {
                        check(window.Error.Length>0 && window.Rows.Single().PendingSetup && !File.Exists(Path.Combine(root,"installed-trainer.txt")),"failed new trainer setup was hidden or reported complete");
                        window.Close();window=Create();task=window.CheckAsync();Pump(()=>task.IsCompleted);
                        check(window.Rows.Single().PendingSetup,"unfinished new trainer disappeared when reopening updates");
                        File.Delete(Path.Combine(root,scenario));
                        task=window.InstallAsync(window.Rows.Single());Pump(()=>task.IsCompleted);
                    }
                    check(window.Error.Length==0 && window.Rows.Count==0 && File.ReadAllText(Path.Combine(root,"installed-trainer.txt"))=="synthetic payload",$"new trainer did not finish installation ({scenario}; rows={window.Rows.Count}; path={main.Games.Single(x=>x.Id=="future-game").Installation?.Directory}): "+window.Error);
                    check(main.Games.Single(x=>x.Id=="future-game").LoadedCheatVersion=="1.0.0","added module was not active in Library");
                    if (scenario == "success") CheckArtworkUpdates(main, window, fixture, icon, logo, check);
                }
                finally
                {
                    window.Close();var added=main.Games.SingleOrDefault(x=>x.Id=="future-game");
                    if(added!=null){HappyCheats.Core.Cheats.CheatStore.ReleaseModule(added.Module);main.Games.Remove(added);}
                }
            }
        }
        finally
        {
            main.ApplyCheatCatalog(null);
            SynchronizationContext.SetSynchronizationContext(context);
        }
    }

    private static BitmapSource Swatch(Color color) => BitmapSource.Create(32, 32, 96, 96, PixelFormats.Bgra32, null,
        Enumerable.Repeat(0xff000000u | (uint)color.R << 16 | (uint)color.G << 8 | color.B, 32 * 32).ToArray(), 32 * 4);

    private static byte[] Png(BitmapSource image)
    {
        using var bytes = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        encoder.Save(bytes);
        return bytes.ToArray();
    }

    private static void CheckArtworkUpdates(MainWindow main, CheatUpdateWindow window, CheatFixture fixture,
        BitmapSource originalIcon, BitmapSource originalLogo, Action<bool, string> check)
    {
        var library = (ListBox)main.FindName("Library");
        var selected = library.SelectedItem;
        var bundled = Directory.CreateDirectory(Path.Combine(fixture.Root, "modules", "future-game", "artwork"));
        File.WriteAllBytes(Path.Combine(bundled.FullName, "icon.png"), Png(originalLogo));
        File.WriteAllBytes(Path.Combine(bundled.FullName, "logo.png"), Png(originalIcon));

        GameItem Verify(string version, BitmapSource icon, BitmapSource logo)
        {
            var item = main.Games.Single(x => x.Id == "future-game");
            check(ReferenceEquals(main.Selected, item) && item.LoadedCheatVersion == version,
                $"the selected trainer did not refresh to {version}");
            library.ScrollIntoView(item);
            main.UpdateLayout();
            var row = (ListBoxItem)library.ItemContainerGenerator.ContainerFromItem(item);
            void VerifyImage(DependencyObject parent, string binding, BitmapSource expected)
            {
                var image = Descendants(parent).OfType<Image>().Single(i =>
                    i.GetBindingExpression(Image.SourceProperty)?.ParentBinding.Path?.Path == binding);
                check(image.Source is BitmapSource displayed && ArtworkChecks.Matches(displayed, expected),
                    $"stale or incorrect {binding} after installing {version}");
            }
            VerifyImage(row, "Icon", icon);
            VerifyImage((ScrollViewer)main.FindName("DetailScroll"), "Selected.Logo", logo);
            return item;
        }
        void Update(string version, byte[]? icon, byte[]? logo)
        {
            fixture.PreparePackage(version, icon, logo);
            main.ApplyCheatCatalog(VerifiedCatalog(fixture));
            check(main.CheatUpdateCount == 1, "newer package for an installed game did not set the badge");
            var task = window.CheckAsync(); Pump(() => task.IsCompleted);
            check(window.Rows.Count == 1 && window.Rows.Single().IsUpdate, $"missing trainer update {version}: " + window.Error);
            task = window.InstallAsync(window.Rows.Single()); Pump(() => task.IsCompleted);
            check(window.Error.Length == 0 && window.Rows.Count == 0, $"failed to apply trainer {version}: " + window.Error);
            check(main.CheatUpdateCount == 0, "completed trainer update did not clear the badge");
        }
        try
        {
            main.SelectGame("future-game");
            var first = Verify("1.0.0", originalIcon, originalLogo);
            check(ArtworkChecks.Matches(GameArtwork.Icon(first.Module, fixture.Root), originalIcon) &&
                ArtworkChecks.Matches(GameArtwork.Logo(first.Module, fixture.Root), originalLogo),
                "bundled artwork took precedence over a signed trainer");
            var nextIcon = Swatch(Colors.Gold);
            var nextLogo = Swatch(Colors.SeaGreen);
            Update("1.0.1", Png(nextIcon), Png(nextLogo));
            Verify("1.0.1", nextIcon, nextLogo);
            // A missing icon and a truncated logo must each fall back without breaking the module.
            Update("1.0.2", null, Png(nextLogo)[..40]);
            var last = Verify("1.0.2", ArtworkChecks.Branding, ArtworkChecks.Branding);
            check(ArtworkChecks.Matches(GameArtwork.Icon(last.Module, fixture.Root), originalLogo) &&
                ArtworkChecks.Matches(GameArtwork.Logo(last.Module, fixture.Root), originalIcon),
                "optional artwork did not fall back to the matching bundled images");
            fixture.PreparePackage("0.9.0", null, null);
            main.ApplyCheatCatalog(VerifiedCatalog(fixture));
            check(main.CheatUpdateCount == 0, "older catalog package raised an update badge");
        }
        finally { library.SelectedItem = selected; }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i=0; i<VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child=VisualTreeHelper.GetChild(parent,i); yield return child;
            foreach(var descendant in Descendants(child)) yield return descendant;
        }
    }
    private static void Pump(Func<bool> done)
    {
        if(done()) return;
        var frame=new DispatcherFrame();var elapsed=Stopwatch.StartNew();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(10)};
        timer.Tick+=(_,_)=>{if(done()||elapsed.Elapsed>TimeSpan.FromSeconds(20))frame.Continue=false;};timer.Start();
        try{Dispatcher.PushFrame(frame);}finally{timer.Stop();}
        if(!done())throw new TimeoutException("Cheat UI fixture timed out.");
    }
    private static void Capture(Window window,string artifacts,string name)
    {
        window.UpdateLayout();
        var bitmap=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(window);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file=File.Create(Path.Combine(artifacts,name));encoder.Save(file);
    }
    private sealed class Handler(CheatFixture fixture,Task gate,Task? bodyGate=null):HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            var package=request.RequestUri!.AbsolutePath.EndsWith(".zip");
            if(package)await gate.WaitAsync(token);
            return new(HttpStatusCode.OK){RequestMessage=request,Content=package && bodyGate!=null
                ? new StreamContent(new GatedStream(fixture.Archive,bodyGate)) : new ByteArrayContent(package?fixture.Archive:fixture.Proof())};
        }
    }
    private sealed class GatedStream(byte[] bytes,Task gate):MemoryStream(bytes)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default)
        {
            if(Position>0) await gate.WaitAsync(token);
            return await base.ReadAsync(buffer[..(int)Math.Min(buffer.Length, Math.Max(1,Length/2))],token);
        }
    }
    private sealed class WorkflowGame(string directory, string id = "future-game", string name = "Future Game"):IGameModule
    {
        public IReadOnlyList<string> GameExecutables => ["FutureGame.exe"];
        public GameDefinition Definition=>new(id,name,"","","FG","",[]);
        public Task<GameInstallation> DiscoverAsync(string? path=null)=>Task.FromResult(new GameInstallation(directory,"synthetic",true,false,false,true,"Synthetic fixture"));
        public Task InstallAsync(GameInstallation installation,IProgress<string>? progress=null)=>Task.CompletedTask;
        public Task RemoveAsync(GameInstallation installation,IProgress<string>? progress=null)=>Task.CompletedTask;
        public Task<TrainerStatus> ReadStatusAsync(GameInstallation installation)=>Task.FromResult(TrainerStatus.Offline());
        public Task SendAsync(GameInstallation installation,TrainerStatus status,string featureId,bool? enabled=null)=>Task.CompletedTask;
        public Task LaunchAsync(GameInstallation installation)=>Task.CompletedTask;
    }
}

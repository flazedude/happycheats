using System.IO;
using System.Windows;
using System.Windows.Controls;
using HappyCheats.Core;
using HappyCheats.Core.Cheats;

namespace HappyCheats.App;

public partial class MainWindow
{
    private void CheatUpdatesClicked(object sender, RoutedEventArgs e) => ShowCheatUpdates(null);

    private void TrainerWarningClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: GameItem game }) return;
        e.Handled = true;
        ShowCheatUpdates(game);
    }

    private void ShowCheatUpdates(GameItem? game)
    {
        if (_cheatWindow != null)
        {
            _cheatWindow.FocusGame(game?.Id, game?.TrainerWarningReason);
            _cheatWindow.Show();
            if (_cheatWindow.WindowState == WindowState.Minimized) _cheatWindow.WindowState = WindowState.Normal;
            _cheatWindow.Activate();
            _ = _cheatWindow.CheckAsync();
            return;
        }
        var window = new CheatUpdateWindow(_cheatConfiguration, _cheatStore, _bundledCheatVersions,
            () => Games, _cheatLoadError, _isolatedUpdates,
            (release, download, progress) => ApplyCheatUpdateAsync(_cheatStore!, release, download, progress), _updateLifetime.Token,
            http: UpdateHttp, checkForUpdates: CheckCheatCatalogAsync)
            { Owner = this, ShowActivated = ShowActivated };
        _cheatWindow = window;
        window.PackageInstalled += () => RefreshCheatVersions();
        window.Closed += (_, _) => { if (_cheatWindow == window) _cheatWindow = null; };
        window.FocusGame(game?.Id, game?.TrainerWarningReason);
        window.Show();
        _ = window.CheckAsync();
    }

    private Task<CheatUpdateCheck> CheckCheatCatalogAsync()
    {
        // A foreground request can join the existing read-only check. Only one check writes the catalog cache.
        if (_cheatCheckTask is { IsCompleted: false }) return _cheatCheckTask;
        return _cheatCheckTask = CheckCoreAsync();
    }

    private async Task<CheatUpdateCheck> CheckCoreAsync()
    {
        if (_isolatedUpdates || _cheatConfiguration == null || _cheatStore == null)
            throw new IOException(Localization.Choose("Open the configured release client to check trainer updates.", "请打开已配置的发布客户端检查修改器更新。"));
        var client = new CheatUpdateClient(UpdateHttp, _cheatConfiguration);
        client.ActivityChanged += activity => Dispatcher.InvokeAsync(() => _cheatWindow?.ReportCatalogActivity(activity));
        var check = await client.CheckAsync(_cheatStore.Root, _updateLifetime.Token);
        ApplyCheatCatalog(check.Catalog);
        return check;
    }

    internal void ApplyCheatCatalog(CheatCatalog? catalog)
    {
        _cheatCatalog = catalog;
        RefreshCheatVersions();
    }

    private async Task CheckCheatsInBackgroundAsync()
    {
        if (_cheatConfiguration == null || _cheatStore == null || _isolatedUpdates) return;
        try { await CheckCheatCatalogAsync(); }
        catch (OperationCanceledException) when (_updateLifetime.IsCancellationRequested) { }
        catch (Exception error) { ClientErrorLog.Write("cheat-version-check", error.Message); }
    }

    private IReadOnlyDictionary<string, string>? _installedCheatVersions;
    public int CheatUpdateCount { get; private set; }
    public string CheatUpdateBadgeLabel => CheatUpdateCount > 99 ? "99+" : CheatUpdateCount.ToString();
    public Visibility CheatUpdateBadgeVisibility => CheatUpdateCount > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string CheatUpdateHint => CheatUpdateCount switch
    {
        0 => Localization.Choose("Check for new trainers and updates", "检查新修改器和可用更新"),
        1 => Localization.Choose("1 new or updated trainer available", "有 1 款修改器可添加或更新"),
        _ => Localization.Choose($"{CheatUpdateCount} new or updated trainers available", $"有 {CheatUpdateCount} 款修改器可添加或更新")
    };

    private void RefreshCheatUpdateBadge()
    {
        var count = 0;
        if (_cheatCatalog != null && _installedCheatVersions != null)
        {
            // Count the entire Library, independent of search, sidebar filters and per-game dialogs.
            var games = Games.ToDictionary(game => game.Id);
            foreach (var release in _cheatCatalog.Games)
            {
                var row = CheatUpdateRow.ForRelease(release, games.GetValueOrDefault(release.Id), _installedCheatVersions, _bundledCheatVersions);
                if (row?.IsUpdate == true) count++;
            }
        }
        if (count == CheatUpdateCount) return;
        CheatUpdateCount = count;
        Notify(nameof(CheatUpdateCount));
        Notify(nameof(CheatUpdateBadgeLabel));
        Notify(nameof(CheatUpdateBadgeVisibility));
        Notify(nameof(CheatUpdateHint));
    }

    private void RefreshCheatVersions(bool loaded = false)
    {
        try
        {
            var installed = _cheatStore?.InstalledVersions(_bundledCheatVersions) ?? _bundledCheatVersions;
            _installedCheatVersions = installed;
            foreach (var game in Games)
            {
                if (loaded) game.LoadedCheatVersion = installed.GetValueOrDefault(game.Id);
                game.DownloadedCheatVersion = installed.GetValueOrDefault(game.Id);
                game.AvailableCheatVersion = _cheatCatalog?.Games.SingleOrDefault(x => x.Id == game.Id)?.Version;
                game.Changed();
            }
            RefreshCheatUpdateBadge();
        }
        catch (Exception error) { _cheatLoadError = error.Message; ClientErrorLog.Write("cheat-version-inventory", error.Message); }
    }

    internal async Task<string> ApplyCheatUpdateAsync(CheatStore store, CheatRelease release, Func<Task> download, Action<string>? progress = null)
    {
        if (_busy || _installingUpdate || _updateHandoff) throw new InvalidOperationException(Localization.Choose("Wait for the current trainer operation, then retry Update.", "请等待当前修改器操作完成后重新点击“更新”。"));
        _busy = true; _controlEpoch++; _pollTimer.Stop(); _controllerTimer.Stop(); _gameOverlay?.Hide();
        RefreshBindings();
        IGameModule? replacement = null;
        GameInstallation? discovered = null;
        var previous = Games.SingleOrDefault(g => g.Id == release.Id);
        var transferred = false;
        try
        {
            progress?.Invoke(Localization.Choose("Checking that the game is closed…", "正在确认游戏已关闭……"));
            while (_polling) await Task.Delay(40, _updateLifetime.Token);
            var path = previous?.Installation?.IsInstalled == true ? previous.Installation.Directory : _paths.GetValueOrDefault(release.Id);
            if (previous != null)
            {
                var before = await previous.Module.DiscoverAsync(path);
                RequireClosed(before, previous.Name);
            }
            await download();
            progress?.Invoke(Localization.Choose("Loading the verified trainer module…", "正在加载已验证的修改器模块……"));
            replacement = await Task.Run(() => store.LoadInstalled(release, UpdateLauncher.CurrentVersion), _updateLifetime.Token);
            progress?.Invoke(Localization.Choose("Finding the game installation…", "正在查找游戏安装目录……"));
            var installation = await replacement.DiscoverAsync(path);
            if (!installation.IsInstalled && path != null) installation = await replacement.DiscoverAsync();
            discovered = installation;
            if (!installation.IsInstalled)
            {
                if (previous == null)
                {
                    Games.Add(new GameItem(replacement, _dataRoot) { Installation = installation,
                        LoadedCheatVersion = release.Version, Status = TrainerStatus.Offline(installation.Message) });
                    transferred = true;
                }
                throw new IOException(Localization.Choose(
                $"{release.Name} downloaded, but its game folder was not found. Choose All games in Library, select the game, use Find in Steam or Browse folder, then click Update again to finish.",
                $"《{release.Name}》修改器已下载，但未找到游戏目录。请在游戏库的“全部游戏”中选择游戏，点击“在 Steam 中查找”或“浏览目录”，然后再次点击“更新”完成安装。"));
            }
            RequireClosed(installation, release.Name);
            if (!installation.Compatible) throw new IOException(Localization.Message(installation.Message));
            _updateLifetime.Token.ThrowIfCancellationRequested();
            // Updating one game never reloads/deactivates unrelated modules.
            previous?.Module.Deactivate();
            if (release.Id != "elden-ring")
            {
                // Elden Ring's Install is a live offline-memory connection, not file setup.
                // Updating it prepares the module; connection remains an explicit action after launch.
                progress?.Invoke(Localization.Choose("Installing trainer files…", "正在安装修改器文件……"));
                var installProgress = new Progress<string>(text => { SetMessage(text); progress?.Invoke(Localization.Message(text)); });
                await Task.Run(() => replacement.InstallAsync(installation, installProgress), _updateLifetime.Token);
                progress?.Invoke(Localization.Choose("Verifying the installed trainer…", "正在验证已安装的修改器……"));
                installation = await Task.Run(() => replacement.DiscoverAsync(installation.Directory), _updateLifetime.Token);
                if (!installation.TrainerInstalled || !installation.Compatible || TrainerVersionWarning.InstallationMismatch(installation))
                    throw new IOException(Localization.Choose("Trainer installation did not verify. ", "修改器安装验证未通过。") + Localization.Message(installation.Message));
            }
            progress?.Invoke(Localization.Choose("Refreshing Library…", "正在刷新游戏库……"));
            var item = new GameItem(replacement, _dataRoot) { Installation = installation,
                Toggles = previous?.Toggles ?? new(),
                Status = await replacement.ReadStatusAsync(installation), LoadedCheatVersion = release.Version };
            if (previous != null) Games[Games.IndexOf(previous)] = item;
            else Games.Add(item);
            transferred = true;
            _cheatLoadError = null;
            if (previous != null) CheatStore.ReleaseModule(previous.Module);
            if (!_captureMode) { _paths[item.Id] = installation.Directory; SaveSettings(); }
            RefreshCheatVersions();
            item.DownloadedCheatVersion = release.Version;
            item.Changed();
            RefreshLibrary();
            var message = release.Id == "elden-ring" ? Localization.Choose(
                "Elden Ring trainer updated. Use Offline launch, then Connect trainer after loading your game.", "艾尔登法环修改器已更新。请离线启动游戏，加载后点击“连接修改器”。")
                : Localization.Choose($"{release.Name} {release.Version} updated and installed. Ready to play — launch the game from Library.",
                    $"《{release.Name}》修改器 {release.Version} 已更新并安装。准备就绪，请从游戏库启动游戏。");
            SetMessage(message);
            return message;
        }
        catch (Exception error)
        {
            // A newly downloaded trainer must remain discoverable when game setup needs a retry.
            if (!transferred && previous == null && replacement != null)
            {
                Games.Add(new GameItem(replacement, _dataRoot) { Installation = discovered,
                    LoadedCheatVersion = release.Version, Status = TrainerStatus.Offline(error.Message) });
                transferred = true;
            }
            RefreshLibrary();
            throw;
        }
        finally
        {
            if (!transferred && replacement != null) CheatStore.ReleaseModule(replacement);
            RefreshCheatVersions();
            _busy = false; RefreshBindings();
            if (!_captureMode && !_updateLifetime.IsCancellationRequested) { _pollTimer.Start(); _controllerTimer.Start(); }
        }
    }

    private static void RequireClosed(GameInstallation installation, string name)
    {
        if (installation.IsRunning) throw new IOException(Localization.Choose(
            $"Close {name}, then click Update again. No game was closed automatically.",
            $"请关闭《{name}》后再次点击“更新”。程序不会自动关闭游戏。"));
    }
}

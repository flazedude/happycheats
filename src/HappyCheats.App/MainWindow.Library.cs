using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using HappyCheats.Core;

namespace HappyCheats.App;

public partial class MainWindow
{
    private bool _scanningLibrary;

    private bool HasSearch => !string.IsNullOrWhiteSpace(SearchBox.Text);
    public string EmptyLibraryTitle => _discoveringGames ? Labels["findingGames"]
        : HasSearch ? Labels["noSearchResults"] : Labels["noInstalledGames"];
    public string EmptyLibraryHint => _discoveringGames ? ""
        : HasSearch ? Labels["searchAgain"] : Labels["findMissingGames"];
    public string EmptyLibraryAction => HasSearch ? Labels["clearSearch"] : Labels["showAllGames"];

    // Filter the view only. Discovery, updates and running-game checks still use the full catalog.
    private bool MatchesLibrary(object item) => item is GameItem game
        && (!InstalledOnly || game.GameIsInstalled)
        && game.SearchText.Contains(SearchBox.Text.Trim(), StringComparison.OrdinalIgnoreCase);

    private async Task<GameInstallation> LocateGameAsync(GameItem game)
    {
        if (_paths.TryGetValue(game.Id, out var path))
        {
            try
            {
                var saved = await game.Module.DiscoverAsync(path);
                if (game.HasGameFiles(saved)) return saved;
            }
            catch (Exception) { /* A moved game can still be found through Steam. */ }
        }
        return await game.Module.DiscoverAsync();
    }

    private void WatchLibrary()
    {
        Activated += async (_, _) => await RefreshInstallationsAsync();
        // Checked includes keyboard navigation. Click also fires when Installed is already selected.
        InstalledGamesButton.Checked += async (_, _) => await RefreshInstallationsAsync();
        InstalledGamesButton.Click += async (_, _) => await RefreshInstallationsAsync();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        var backgroundTicks = 0;
        timer.Tick += async (_, _) =>
        {
            // Steam discovery is for missing games only. While another game
            // has focus, leave the disk alone between minute checks. Bringing
            // the Library forward or clicking Installed still refreshes now.
            if (!IsActive && _controllerProcessIds.Count == 1 && ++backgroundTicks < 4) return;
            backgroundTicks = 0;
            await RefreshInstallationsAsync();
        };
        Closed += (_, _) => timer.Stop();
        if (!_captureMode) timer.Start();
    }

    internal async Task RefreshInstallationsAsync()
    {
        if (_scanningLibrary || _busy || _updateLifetime.IsCancellationRequested) return;
        _scanningLibrary = true;
        try
        {
            // Coalesce Checked and Click and let the current filter/selection change finish.
            await Dispatcher.Yield(DispatcherPriority.Background);
            if (_busy || _updateLifetime.IsCancellationRequested) return;

            // A filter refresh alone cannot find a game that was missing at startup.
            // Leave detected games and their live trainer sessions alone.
            var results = await Task.WhenAll(Games.Where(game => !game.GameIsInstalled).Select(async game =>
            {
                var previous = game.Installation;
                GameInstallation found;
                try { found = await LocateGameAsync(game); }
                catch (Exception error) { found = new("", "", false, false, false, false, error.Message); }
                return (game, previous, found);
            }));
            if (_busy || _updateLifetime.IsCancellationRequested) return;

            foreach (var (game, previous, found) in results)
            {
                // A manual scan, installer or trainer replacement takes precedence.
                if (!Games.Contains(game) || !ReferenceEquals(previous, game.Installation)) continue;
                if (!found.IsInstalled && previous?.IsInstalled != true) continue;
                game.Installation = found;
                game.Status = TrainerStatus.Offline(found.Message);
                game.Changed();
                if (game == _selected)
                {
                    _controlEpoch++;
                    ResetGameWindow();
                    SetMessage(game.Status.Message);
                    RefreshBindings();
                }
            }
            RefreshCheatUpdateBadge();
            // A temporarily missing executable can reappear under a still-valid cached installation.
            if (InstalledOnly && Games.Any(game => MatchesLibrary(game) != Library.Items.Contains(game)))
                RefreshLibrary();
        }
        finally { _scanningLibrary = false; }
    }

    internal void RefreshLibrary()
    {
        CollectionViewSource.GetDefaultView(Games).Refresh();
        EnsureLibrarySelection();
        Notify(nameof(EmptyLibraryTitle));
        Notify(nameof(EmptyLibraryHint));
        Notify(nameof(EmptyLibraryAction));
    }

    private void EnsureLibrarySelection()
    {
        // A trainer update can replace the selected module with a new instance of the same game.
        if (Library.SelectedItem == null && Library.HasItems)
            Library.SelectedItem = Library.Items.Cast<GameItem>().FirstOrDefault(g => g.Id == _selected?.Id)
                ?? Library.Items[0];
        if (!Library.HasItems) SelectLibraryItem(null);
    }

    public void SetInstalledOnly(bool installedOnly, bool persist = true)
    {
        InstalledOnly = installedOnly;
        if (persist)
        {
            _paths["__library_filter"] = installedOnly ? "installed" : "all";
            SaveSettings();
        }
        Notify(nameof(InstalledOnly));
        Notify(nameof(AllGames));
        RefreshLibrary();
    }

    private void LibraryFilterChanged(object sender, RoutedEventArgs e)
    {
        var installed = sender == InstalledGamesButton;
        if (installed != InstalledOnly) SetInstalledOnly(installed);
    }

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (Library != null) RefreshLibrary();
    }

    private void ShowAllGamesClicked(object sender, RoutedEventArgs e)
    {
        if (HasSearch) SearchBox.Clear();
        else SetInstalledOnly(false);
    }
}

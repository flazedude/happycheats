using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace HappyCheats.App;

public partial class MainWindow
{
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

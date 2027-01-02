using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Diagnostics;
using HappyCheats.Core.Cheats;
using HappyCheats.Core.Updates;

namespace HappyCheats.App;

public partial class CheatUpdateWindow : Window, INotifyPropertyChanged
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };
    private readonly CheatUpdateClient? _client;
    private readonly CheatStore? _store;
    private readonly IReadOnlyDictionary<string, string> _bundled;
    private readonly Dictionary<string, string> _names;
    private readonly Func<IEnumerable<GameItem>> _games;
    private readonly bool _isolated;
    private readonly Func<CheatRelease, Func<Task>, Action<string>, Task<string>> _apply;
    private readonly HashSet<string> _unfinished = new(StringComparer.Ordinal);
    private readonly CancellationToken _lifetime;
    private readonly Func<Task<CheatUpdateCheck>>? _checkForUpdates;
    private string? _gameId;
    private string _focusReason = "";
    private CheatUpdateCheck? _check;
    private bool _busy;
    private string _status = "", _error = "";
    private readonly Stopwatch _elapsed = new();
    private readonly DispatcherTimer _progressTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Queue<string> _log = new();
    private string _stage = "", _batchPrefix = "";
    private long _received, _total;
    private int _operation;
    private bool _checking, _determinate;
    private int _downloadBucket = -1;
    public bool IsWorking => _busy;
    public bool IsIndeterminate => _busy && !_determinate;
    public double ProgressPercent => _total > 0 ? Math.Clamp(100d * _received / _total, 0, 100) : 0;
    public string ActivityLog => string.Join(Environment.NewLine, _log);
    public string LogLabel => Localization.Choose("Update log", "更新日志");
    public string CopyLogLabel => Localization.Choose("Copy log", "复制日志");
    public string ProgressDetails => (_determinate ? $"{ProgressPercent:F0}% · " + (_total < 1048576
        ? $"{_received / 1024d:F1} / {_total / 1024d:F1} KB · " : $"{_received / 1048576d:F1} / {_total / 1048576d:F1} MB · ") : "")
        + Localization.Choose($"Elapsed {_elapsed.Elapsed:mm\\:ss}", $"已用时 {_elapsed.Elapsed:mm\\:ss}");
    public ObservableCollection<CheatUpdateRow> Rows { get; } = new();
    public string WindowTitle => Localization.Choose("Cheat updates", "修改器更新")
        + (_gameId == null ? "" : " · " + _names.GetValueOrDefault(_gameId, _gameId));
    public string FocusReason => _focusReason;
    public string Introduction => _gameId == null
        ? Localization.Choose("Close the affected games first. Update All installs updates for trainers in your Library. Use Add trainer for new games.",
            "请先关闭相关游戏。“全部更新”会逐个更新游戏库中已有的修改器。如需添加新修改器，请点击“添加修改器”。")
        : Localization.Choose("Close the game first. HappyCheats downloads, verifies and installs the trainer.", "请先关闭游戏。HappyCheats 会下载、验证并安装修改器。");
    public string CheckLabel => _gameId == null ? Localization.Choose("Check for updates", "检查更新")
        : Localization.Choose("Check this game", "检查此游戏更新");
    public string UpdateAllLabel => Localization.Choose("Update All", "全部更新");
    public Visibility UpdateAllVisibility => _gameId == null ? Visibility.Visible : Visibility.Collapsed;
    public string Status => _status;
    public string Error => _error;

    internal CheatUpdateWindow(CheatFeedConfiguration? configuration, CheatStore? store, IReadOnlyDictionary<string, string> bundled,
        Func<IEnumerable<GameItem>> games, string? startupError, bool isolated, Func<CheatRelease, Func<Task>, Task<string>> apply, CancellationToken lifetime,
        HttpClient? http = null, Func<Task<CheatUpdateCheck>>? checkForUpdates = null)
        : this(configuration, store, bundled, games, startupError, isolated, (release, download, _) => apply(release, download), lifetime, http, checkForUpdates) { }

    internal CheatUpdateWindow(CheatFeedConfiguration? configuration, CheatStore? store, IReadOnlyDictionary<string, string> bundled,
        Func<IEnumerable<GameItem>> games, string? startupError, bool isolated, Func<CheatRelease, Func<Task>, Action<string>, Task<string>> apply, CancellationToken lifetime,
        HttpClient? http = null, Func<Task<CheatUpdateCheck>>? checkForUpdates = null)
    {
        _store = store; _bundled = bundled; _games = games; _names = games().ToDictionary(x => x.Id, x => x.Name);
        _isolated = isolated; _apply = apply; _lifetime = lifetime;
        _checkForUpdates = checkForUpdates;
        if (configuration != null) _client = new(http ?? Http, configuration);
        _error = startupError ?? "";
        InitializeComponent(); DataContext = this; ThemeManager.Attach(this); WindowLayout.Attach(this);
        _progressTimer.Tick += (_, _) => Refresh();
        Closed += (_, _) => _progressTimer.Stop();
        Closing += (_, e) => { if (_busy && !_lifetime.IsCancellationRequested) { e.Cancel = true; Hide(); } };
        try { Populate(); } catch (Exception error) { Report(error); }
    }

    internal void FocusGame(string? id, string? reason = null)
    {
        _gameId = id; _focusReason = reason ?? "";
        try { Populate(); } catch (Exception error) { Report(error); }
        Refresh();
    }

    private void Populate()
    {
        var installed = _store?.InstalledVersions(_bundled) ?? new Dictionary<string, string>(_bundled);
        Rows.Clear();
        var games = _games().ToDictionary(x => x.Id);
        foreach (var release in (_check?.Catalog.Games ?? []).OrderBy(x => _names.GetValueOrDefault(x.Id, x.Name), StringComparer.CurrentCultureIgnoreCase))
        {
            if (_gameId != null && release.Id != _gameId) continue;
            games.TryGetValue(release.Id, out var game);
            var row = CheatUpdateRow.ForRelease(release, game, installed, _bundled, _unfinished.Contains(release.Id + "/" + release.Version));
            if (row == null) continue;
            _names[release.Id] = row.Name;
            Rows.Add(row);
        }
    }

    public Task CheckAsync() => OperateAsync(async () =>
    {
        _checking = true;
        RequireConfigured();
        SetStage(Localization.Choose("Checking signed trainer catalogs on the LAN and GitHub…", "正在检查局域网和 GitHub 上的签名修改器目录……"));
        _check = _checkForUpdates != null ? await _checkForUpdates() : await _client!.CheckAsync(_store!.Root, _lifetime);
        Populate();
        var count = Rows.Count;
        _status = count == 0 ? Localization.Choose("No new trainers or trainer updates available. For trainer setup or repair, use Install / update on the game's Library page.",
                "暂无新修改器或修改器更新。如需安装或修复，请在该游戏的游戏库页面点击“安装 / 更新”。")
            : Localization.Choose($"{count} trainers available to add, update or finish installing.", $"有 {count} 款修改器可添加、更新或继续安装。");
        AppendLog(_status);
    });

    private void RequireConfigured()
    {
        if (_isolated) throw new IOException(Localization.Choose("Cheat downloads are unavailable in this isolated preview. Open the published client to update.", "隔离预览不提供修改器下载，请打开发布客户端进行更新。"));
        if (_client == null || _store == null) throw new IOException(Localization.Choose("Cheat updates require the official trusted update configuration. Use the complete official client or restore its update settings.", "修改器更新需要官方受信任的更新配置。请使用完整官方客户端或恢复其更新设置。"));
    }

    internal Task UpdateAllAsync() => OperateAsync(async () =>
    {
        RequireConfigured();
        if (_gameId != null || _check == null)
            throw new IOException(Localization.Choose("Open Update from Library and check for updates first.", "请先从游戏库打开“更新”并检查更新。"));

        // Each installation rebuilds Rows. Snapshot the displayed updates and leave additions opt-in.
        var updates = Rows.Where(row => !row.NewTrainer && row.InstalledVersion != null && (row.IsUpdate || row.PendingSetup)).ToArray();
        if (updates.Length == 0)
        {
            SetStage(Localization.Choose("No updates are available for trainers in your Library.", "游戏库中已有的修改器暂无可用更新。"));
            return;
        }

        int failed = 0;
        string? firstError = null;
        for (var i = 0; i < updates.Length; i++)
        {
            _lifetime.ThrowIfCancellationRequested();
            var row = updates[i];
            ++_operation; // Ignore queued progress from the previous game.
            _received = _total = 0;
            _error = "";
            SetStage($"{i + 1}/{updates.Length} · {row.Name}");
            _batchPrefix = _status + " · ";
            try { await InstallCoreAsync(row); }
            catch (Exception error) when (!_lifetime.IsCancellationRequested)
            {
                Report(error, row.Name);
                firstError ??= _error;
                failed++;
            }
            finally { _batchPrefix = ""; }
        }
        _lifetime.ThrowIfCancellationRequested();
        _error = firstError ?? "";
        SetStage(failed == 0
            ? Localization.Choose($"All trainer updates completed ({updates.Length}/{updates.Length}).", $"修改器已全部更新（{updates.Length}/{updates.Length}）。")
            : Localization.Choose($"Updated {updates.Length - failed}/{updates.Length}. Check the log for failures, then retry the remaining updates.",
                $"已更新 {updates.Length - failed}/{updates.Length}。请查看更新日志，解决问题后重试剩余更新。"));
    });

    internal Task InstallAsync(CheatUpdateRow row) => OperateAsync(async () =>
    {
        RequireConfigured();
        SetStage(Localization.Choose($"Updating {row.Name}…", $"正在更新《{row.Name}》的修改器……"));
        if (_check == null || row.Release == null)
        {
            _check = _checkForUpdates != null ? await _checkForUpdates() : await _client!.CheckAsync(_store!.Root, _lifetime);
            Populate();
            row = Rows.SingleOrDefault(x => x.Id == row.Id) ?? throw new IOException(Localization.Choose("No trainer update is available for this installed game. Check again or use its Library setup action.", "此已安装游戏暂无修改器更新，请重新检查或使用游戏库中的安装操作。"));
        }
        await InstallCoreAsync(row);
    });

    private async Task InstallCoreAsync(CheatUpdateRow row)
    {
        var existing = _games().SingleOrDefault(game => game.Id == row.Id);
        if (existing == null && !row.NewTrainer)
            throw new IOException(Localization.Choose("This trainer is no longer in your Library. Check for updates again.", "此修改器已不在游戏库中，请重新检查更新。"));
        if (existing != null && !existing.GameIsInstalled && !row.PendingSetup)
            throw new IOException(Localization.Choose("Game installation not found. Use Find in Steam or Browse folder in Library, then check for updates again.", "未找到游戏安装目录。请在游戏库中点击“在 Steam 中查找”或“浏览目录”，然后重新检查更新。"));
        if (row.Release == null) throw new IOException(Localization.Choose("No trainer package is published for this game yet. Use Install / update in its Library page.", "此游戏尚未发布独立修改器包，请在游戏页面点击“安装 / 更新”。"));
        if (row.InstalledVersion != null && ReleaseVersion.Parse(row.InstalledVersion).CompareTo(ReleaseVersion.Parse(row.Release.Version)) > 0)
            throw new IOException(Localization.Choose("Your bundled trainer is newer than this package. Use Install / update in its Library page.", "内置修改器比此包更新，请在游戏页面点击“安装 / 更新”。"));
        CheatStore.RequireCompatible(row.Release, UpdateLauncher.CurrentVersion);
        _unfinished.Add(row.Id + "/" + row.Release.Version);
        var operation = _operation;
        try
        {
            _status = await _apply(row.Release, async () =>
            {
                var bytes = new Progress<UpdateProgress>(p =>
                {
                    if (!_busy || operation != _operation || !_determinate) return;
                    _received = p.BytesReceived; _total = p.TotalBytes;
                    var bucket = (int)ProgressPercent / 10;
                    if (bucket != _downloadBucket) { _downloadBucket = bucket; AppendLog(ProgressDetails); }
                    Refresh();
                });
                // Cache verification/extraction must also leave the progress window responsive.
                await Task.Run(() => _client!.InstallAsync(_check!, row.Release, _store!, UpdateLauncher.CurrentVersion, bytes, _lifetime), _lifetime);
            }, text => { if (_busy && operation == _operation) SetStage(text); });
            _unfinished.Remove(row.Id + "/" + row.Release.Version);
            _error = "";
            _focusReason = "";
            AppendLog(_status);
        }
        finally { Populate(); PackageInstalled?.Invoke(); }
    }

    private async Task OperateAsync(Func<Task> action)
    {
        if (_busy)
        {
            Report(new InvalidOperationException(Localization.Choose("A cheat update operation is already running. Wait for it to finish and retry.", "修改器更新操作正在进行，请等待完成后重试。")));
            return;
        }
        _busy = true; _checking = false; _error = ""; _determinate = false; _received = _total = 0; _downloadBucket = -1;
        ++_operation;
        void Activity(CheatUpdateActivity activity) => DispatchActivity(activity, _operation);
        if (_client != null) _client.ActivityChanged += Activity;
        _elapsed.Restart(); _progressTimer.Start(); Refresh();
        try { await action(); }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        { _status = Localization.Choose("Update canceled because HappyCheats is closing. Retry after reopening.", "HappyCheats 正在关闭，更新已取消。重新打开后可重试。"); AppendLog(_status); }
        catch (Exception error)
        {
            _status = Localization.Choose("Update failed. Resolve the error below, then retry the same action.", "更新失败。请解决下方错误，然后重试同一操作。");
            Report(error);
        }
        finally
        {
            if (_client != null) _client.ActivityChanged -= Activity;
            _elapsed.Stop(); _progressTimer.Stop(); _busy = false; _checking = false; _determinate = false; Refresh();
        }
    }

    private void SetStage(string text, bool downloading = false)
    {
        _determinate = downloading;
        _status = _batchPrefix + text;
        if (_stage != text) { _stage = text; AppendLog(text); }
        Refresh();
    }

    private void AppendLog(string text)
    {
        _log.Enqueue($"[{DateTime.Now:HH:mm:ss}] {text.ReplaceLineEndings(" ")}");
        while (_log.Count > 300) _log.Dequeue();
        Refresh();
    }

    internal void ReportCatalogActivity(CheatUpdateActivity activity)
    {
        if (_checking) DispatchActivity(activity, _operation);
    }

    private void DispatchActivity(CheatUpdateActivity activity, int operation)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(() => DispatchActivity(activity, operation)); return; }
        if (!_busy || operation != _operation) return;
        // The signed LAN addresses identify mirrors, even after a DHCP change.
        var source = activity.Source == null ? "" : new Uri(activity.Source).Authority switch
        {
            "192.168.2.76:17845" => "JACK-PC",
            "192.168.2.59:17845" => "GPD-PC",
            "192.168.2.51:17845" => "JACK-NAS",
            var authority => authority
        };
        var text = activity.Stage switch
        {
            CheatUpdateStage.CheckingSource => Localization.Choose($"Checking {source}…", $"正在检查 {source}……"),
            CheatUpdateStage.SourceVerified => Localization.Choose($"Verified signed catalog from {source}.", $"已验证 {source} 的签名目录。"),
            CheatUpdateStage.SourceUnavailable => Localization.Choose($"{source} unavailable; trying the next matching source…", $"{source} 不可用，正在尝试下一个匹配来源……"),
            CheatUpdateStage.SelectingCatalog => Localization.Choose("Comparing signed catalogs and checking cached catalog…", "正在比较签名目录并检查缓存目录……"),
            CheatUpdateStage.CheckingCache => Localization.Choose("Verifying package identity and cached files…", "正在验证包身份和缓存文件……"),
            CheatUpdateStage.ReusingCache => Localization.Choose("Verified cached package; continuing setup…", "缓存包已验证，正在继续安装……"),
            CheatUpdateStage.RepairingCache => Localization.Choose("Preparing a verified package download / cache repair…", "正在准备下载已验证的包 / 修复缓存……"),
            CheatUpdateStage.Connecting => Localization.Choose($"Connecting to {source}…", $"正在连接 {source}……"),
            CheatUpdateStage.Downloading => Localization.Choose($"Downloading from {source}…", $"正在从 {source} 下载……"),
            CheatUpdateStage.VerifyingPackage => Localization.Choose("Verifying package size and SHA-256…", "正在验证包大小和 SHA-256……"),
            CheatUpdateStage.Extracting => Localization.Choose("Extracting trainer files…", "正在解压修改器文件……"),
            CheatUpdateStage.VerifyingModule => Localization.Choose("Verifying extracted module and payload…", "正在验证解压后的模块和载荷……"),
            _ => Localization.Choose("Saving verified trainer package…", "正在保存已验证的修改器包……")
        };
        if (activity.Stage == CheatUpdateStage.Connecting) { _received = _total = 0; _downloadBucket = -1; }
        SetStage(text, activity.Stage == CheatUpdateStage.Downloading);
    }

    private void Report(Exception error, string? game = null)
    {
        _error = game == null ? error.Message : $"{game} · {error.Message}";
        AppendLog(Localization.Choose("Error: ", "错误：") + _error);
        ClientErrorLog.Write("cheat-updates", _error);
    }
    private void CopyLogClicked(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(ActivityLog); }
        catch (Exception error) { Report(error); }
    }
    private void LogTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox { SelectionLength: 0 } log) log.ScrollToEnd();
    }
    private async void CheckClicked(object sender, RoutedEventArgs e) => await CheckAsync();
    private async void UpdateAllClicked(object sender, RoutedEventArgs e) => await UpdateAllAsync();
    private async void GameUpdateClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: CheatUpdateRow row })
        {
            await InstallAsync(row);
        }
    }
    public void RefreshLanguage() { try { Populate(); } catch (Exception error) { Report(error); } Refresh(); }
    private void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
    public event PropertyChangedEventHandler? PropertyChanged;
    internal event Action? PackageInstalled;
}

public sealed record CheatUpdateRow(string Id, string Name, string? InstalledVersion, CheatRelease? Release, bool PendingSetup = false, bool NewTrainer = false)
{
    // Use the same version and game discovery rules in the Library badge and the updates window.
    internal static CheatUpdateRow? ForRelease(CheatRelease release, GameItem? game, IReadOnlyDictionary<string, string> installed,
        IReadOnlyDictionary<string, string> bundled, bool unfinished = false)
    {
        var current = installed.GetValueOrDefault(release.Id);
        var gameInstalled = game?.GameIsInstalled == true;
        var pendingAddition = current != null && !bundled.ContainsKey(release.Id)
            && (!gameInstalled || game?.Installation?.TrainerInstalled != true);
        if (game != null && !gameInstalled && !pendingAddition && !unfinished) return null;
        if (game != null && (current == null || TrainerVersionWarning.Newer(game.LoadedCheatVersion, current))) current = game.LoadedCheatVersion;
        // A downloaded receipt alone does not mean setup in the game finished.
        var pending = (unfinished || game?.NeedsCheatReload == true || pendingAddition || game == null && current != null)
            && (current == null || ReleaseVersion.Parse(release.Version).CompareTo(ReleaseVersion.Parse(current)) >= 0);
        var row = new CheatUpdateRow(release.Id, game?.Name ?? release.Name, current, release, pending, game == null);
        return row.IsUpdate || pending ? row : null;
    }

    public bool IsUpdate => Release != null && (InstalledVersion == null || ReleaseVersion.Parse(Release.Version).CompareTo(ReleaseVersion.Parse(InstalledVersion)) > 0);
    public string Versions => Localization.Choose($"Current: {InstalledVersion ?? "Not installed"}   ·   Available: {Release?.Version ?? "Check for updates"}",
        $"当前版本：{InstalledVersion ?? "未安装"}   ·   可用版本：{Release?.Version ?? "请检查更新"}")
        + (PendingSetup ? Localization.Choose(" · Setup unfinished", " · 安装尚未完成") : "");
    public string Notes => Release == null ? "" : Localization.Choose(Release.NotesEnglish, string.IsNullOrWhiteSpace(Release.NotesChinese) ? Release.NotesEnglish : Release.NotesChinese);
    public string ActionLabel => Release != null && (Release.ContractVersion != 1 || ReleaseVersion.Parse(Release.MinimumClientVersion).CompareTo(ReleaseVersion.Parse(UpdateLauncher.CurrentVersion)) > 0)
        ? Localization.Choose("Client needed", "需更新客户端") : PendingSetup && !IsUpdate ? Localization.Choose("Finish update", "完成更新")
        : NewTrainer || InstalledVersion == null ? Localization.Choose("Add trainer", "添加修改器")
        : Localization.Choose(IsUpdate ? "Update" : "Install", IsUpdate ? "更新" : "安装");
    public string AccessibleAction => Name + " · " + ActionLabel;
}

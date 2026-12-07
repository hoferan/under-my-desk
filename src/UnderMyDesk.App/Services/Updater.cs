using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows.Threading;
using Velopack;
using Velopack.Sources;

namespace UnderMyDesk.App.Services;

/// <summary>What <see cref="Updater.ApplyOnExit"/> does with a downloaded update.</summary>
public enum ExitUpdate
{
    None,
    Install,
    Restart,
}

public enum UpdateState
{
    /// <summary>A dev build or the single-file exe. Velopack updates only the installed app and the portable zip.</summary>
    NotInstalled,
    UpToDate,
    Checking,
    Downloading,
    Ready,
    Failed,
}

/// <summary>
/// Checks GitHub Releases for a newer version and downloads it in the background. A downloaded update is applied when
/// the app exits: <see cref="RestartToUpdate"/> restarts into the new version, a plain quit installs it without
/// restarting. One still waiting at the next start is installed then, see <see cref="ApplyPendingAtStart"/>.
/// </summary>
public sealed partial class Updater : ObservableObject, IDisposable
{
    static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(30);
    static readonly TimeSpan CheckInterval = TimeSpan.FromHours(12);

    /// <summary>Passed to the app when it restarts after installing an update at start.</summary>
    public const string RestartedForUpdateArg = "--updated";

    UpdateManager? _manager;
    bool _previews;
    // Set when the feed changed during a check, so the finished check is followed by one on the new feed.
    bool _feedChanged;
    readonly Func<bool, UpdateManager> _createManager;
    DispatcherTimer? _timer;
    VelopackAsset? _pending;
    bool _restart;
    bool _checking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(CanCheck), nameof(IsReady))]
    private UpdateState _state;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    private string? _newVersion;

    Updater(UpdateManager? manager, Func<bool, UpdateManager>? createManager = null)
    {
        _manager = manager;
        _createManager = createManager ?? (previews => new UpdateManager(new GithubSource(AppInfo.RepoUrl, null, prerelease: previews)));
        _state = manager is null ? UpdateState.NotInstalled : UpdateState.UpToDate;
    }

    /// <summary>An updater that does nothing, for dev runs and tests.</summary>
    public static Updater NotInstalled { get; } = new(null);

    /// <summary>For tests: an updater with a manager that is not installed, and a stand-in for building the next one.</summary>
    internal static Updater WithManagerForTests(UpdateManager manager, Func<bool, UpdateManager> createManager) =>
        new(manager, createManager);

    /// <summary>For tests: reports <paramref name="version"/> as ready. Restarting does nothing, as nothing was downloaded.</summary>
    internal static Updater ReadyForTests(string version, string? notes = null) =>
        new(null) { PendingNotes = notes, NewVersion = version, State = UpdateState.Ready };

    /// <summary>
    /// The Markdown notes that came with the downloaded update, written by the release build. Null when it has
    /// none, as packages up to 1.0.0 do.
    /// </summary>
    public string? PendingNotes { get; private set; }

    /// <summary>The GitHub release of the downloaded or downloading version.</summary>
    public string? ReleaseUrl => NewVersion is null ? null : AppInfo.ReleaseUrl(NewVersion);

    /// <summary>Raised once per downloaded version, on the UI thread.</summary>
    public event Action<string>? UpdateReady;

    public string StatusText => UpdateText.Status(State, NewVersion);

    public bool CanCheck => State is UpdateState.UpToDate or UpdateState.Failed;

    public bool IsReady => State == UpdateState.Ready;

    /// <summary>
    /// Whether pre-releases count as updates. Changing it points the updater at the other feed; a downloaded update
    /// stays pending. Velopack never offers a version below the installed one, so turning it off does not downgrade.
    /// Turning it on after <see cref="Start"/> checks right away, so the user does not wait up to 12 hours.
    /// </summary>
    public bool Previews
    {
        get => _previews;
        set
        {
            if (_previews == value)
                return;
            if (_manager is null)
            {
                _previews = value;
                return;
            }
            UpdateManager manager;
            try
            {
                manager = _createManager(value);
            }
            catch (Exception ex)
            {
                // Keep the old feed and the old value, so the two still agree.
                Log.Write($"switching the update feed failed: {ex.Message}");
                return;
            }
            _previews = value;
            _manager = manager;
            if (_checking)
                _feedChanged = true;
            else if (value && _timer is not null && CanCheck)
                _ = CheckAsync();
        }
    }

    public static Updater ForThisApp()
    {
        try
        {
            var manager = new UpdateManager(new GithubSource(AppInfo.RepoUrl, null, prerelease: false));
            if (!manager.IsInstalled)
            {
                Log.Write("not installed, update checks are off");
                return NotInstalled;
            }
            var updater = new Updater(manager);
            if (manager.UpdatePendingRestart is { } pending)
                updater.SetReady(pending, announce: false);
            return updater;
        }
        catch (Exception ex)
        {
            Log.Write($"update manager failed: {ex.Message}");
            return NotInstalled;
        }
    }

    /// <summary>Checks after a short delay, so the check does not slow the start, and then every 12 hours.</summary>
    public void Start()
    {
        if (_manager is null || _timer is not null)
            return;
        _timer = new DispatcherTimer { Interval = FirstCheckDelay };
        _timer.Tick += async (_, _) =>
        {
            _timer.Interval = CheckInterval;
            await CheckAsync();
        };
        _timer.Start();
    }

    /// <summary>
    /// Looks for a newer release and downloads it. While an update waits, Settings keeps showing it as ready, and
    /// only a newer release is downloaded, which then replaces it.
    /// </summary>
    public async Task CheckAsync()
    {
        if (_manager is null || _checking || !UpdatePlan.ShouldCheck(State))
            return;
        _checking = true;
        // One manager for the whole check, so the update found on a feed is downloaded from the same feed.
        var manager = _manager;
        var pending = _pending;
        try
        {
            if (pending is null)
                State = UpdateState.Checking;
            var update = await manager.CheckForUpdatesAsync();
            var found = update?.TargetFullRelease;
            var outcome = UpdatePlan.AfterCheck(found is not null, pending is not null,
                found is not null && pending is not null && found.Version > pending.Version);
            if (outcome == CheckOutcome.UpToDate)
                State = UpdateState.UpToDate;
            if (outcome != CheckOutcome.Download)
                return;
            var version = found!.Version.ToString();
            if (pending is null)
            {
                NewVersion = version;
                State = UpdateState.Downloading;
            }
            Log.Write($"downloading version {version}");
            await manager.DownloadUpdatesAsync(update!);
            SetReady(found, announce: true);
        }
        catch (Exception ex)
        {
            // Mostly no network. The next timed check tries again; a downloaded update stays ready.
            Log.Write($"update check failed: {ex.Message}");
            if (pending is null)
                State = UpdateState.Failed;
        }
        finally
        {
            _checking = false;
            if (_feedChanged)
            {
                _feedChanged = false;
                _ = CheckAsync();
            }
        }
    }

    void SetReady(VelopackAsset asset, bool announce)
    {
        _pending = asset;
        // Set before the version, whose change tells the views to look.
        PendingNotes = string.IsNullOrWhiteSpace(asset.NotesMarkdown) ? null : asset.NotesMarkdown;
        NewVersion = asset.Version.ToString();
        State = UpdateState.Ready;
        Log.Write($"version {NewVersion} is ready");
        if (announce)
            UpdateReady?.Invoke(NewVersion);
    }

    /// <summary>
    /// Installs an update downloaded during an earlier run and restarts into it, before tracking starts. The open
    /// walk is already in the database and continues after the restart. <paramref name="releaseInstance"/> runs
    /// first, so the restarted app can claim the single instance. Returns false when nothing was applied; on success
    /// the process ends here.
    /// </summary>
    public bool ApplyPendingAtStart(bool restartedForUpdate, Action releaseInstance)
    {
        if (_manager is null)
            return false;
        if (!UpdatePlan.ApplyAtStart(_pending is not null, restartedForUpdate))
        {
            if (_pending is not null)
                Log.Write($"version {NewVersion} is still waiting after a restart for it, leaving it for the next exit");
            return false;
        }
        try
        {
            Log.Write($"installing version {NewVersion} at start");
            releaseInstance();
            _manager.WaitExitThenApplyUpdates(_pending, silent: true, restart: true, [RestartedForUpdateArg]);
            Environment.Exit(0);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write($"installing the update at start failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>Quits through the normal shutdown, which saves the open walk, and then restarts into the update.</summary>
    public void RestartToUpdate()
    {
        if (_pending is null)
            return;
        _restart = true;
        App.Quit();
    }

    /// <summary>
    /// Call last when the app exits. Hands a downloaded update to Velopack's updater, which waits for this process
    /// to end before it installs. Pass true for <paramref name="sessionEnding"/> when Windows logs off or shuts down.
    /// </summary>
    public void ApplyOnExit(bool sessionEnding)
    {
        var step = ExitUpdateFor(_pending is not null, _restart, sessionEnding);
        if (_manager is null || _pending is null || step == ExitUpdate.None)
            return;
        try
        {
            Log.Write(step == ExitUpdate.Restart ? $"restarting into version {NewVersion}" : $"installing version {NewVersion} on exit");
            if (step == ExitUpdate.Restart)
                _manager.ApplyUpdatesAndRestart(_pending);
            else
                _manager.WaitExitThenApplyUpdates(_pending, silent: true, restart: false);
        }
        catch (Exception ex)
        {
            Log.Write($"applying the update failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Nothing is applied while Windows logs off or shuts down, because the updater could be killed halfway. The
    /// update stays downloaded and the next start installs it.
    /// </summary>
    public static ExitUpdate ExitUpdateFor(bool pending, bool restart, bool sessionEnding) =>
        !pending || sessionEnding ? ExitUpdate.None : restart ? ExitUpdate.Restart : ExitUpdate.Install;

    public void Dispose() => _timer?.Stop();
}

/// <summary>Texts for the update line in Settings.</summary>
public static class UpdateText
{
    public static string Status(UpdateState state, string? version) => state switch
    {
        UpdateState.NotInstalled => "Updates work in the installed app.",
        UpdateState.Checking => "Checking for updates…",
        UpdateState.Downloading => $"Downloading version {version}…",
        UpdateState.Ready => $"Version {version} is ready. Restart to update.",
        UpdateState.Failed => "Couldn't check for updates. Under My Desk tries again later.",
        _ => "Up to date.",
    };

    public static string Button(UpdateState state) => state == UpdateState.Ready ? "Restart now" : "Check for updates";
}

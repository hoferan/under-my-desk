using CommunityToolkit.WinUI.Notifications;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Text;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.Services;

/// <summary>Windows toasts for saved walks, the daily goal and a downloaded update. A failing toast never affects tracking.</summary>
public sealed class Toasts : IDisposable
{
    readonly TrackerService _tracker;
    readonly Updater _updater;

    public Toasts(TrackerService tracker, Updater updater)
    {
        _tracker = tracker;
        _updater = updater;
        _tracker.WalkSaved += OnWalkSaved;
        _tracker.GoalReached += OnGoalReached;
        _updater.UpdateReady += OnUpdateReady;
    }

    public void Dispose()
    {
        _tracker.WalkSaved -= OnWalkSaved;
        _tracker.GoalReached -= OnGoalReached;
        _updater.UpdateReady -= OnUpdateReady;
    }

    static void OnUpdateReady(string version) => Show(UpdateReady(version));

    /// <summary>Clicking it opens Settings > About; its button restarts into the update.</summary>
    internal static ToastContentBuilder UpdateReady(string version) =>
        AppCommand.Open("About").AddTo(new ToastContentBuilder())
            .AddText("Update ready")
            .AddText($"Under My Desk {version} is ready. Restart now, or it installs when you quit.")
            .AddButton(AppCommand.Restart.AddTo(new ToastButton().SetContent("Restart now")));

    void OnWalkSaved(Walk walk)
    {
        Show(Text(AppCommand.Open("Today"), "Walk saved", WalkSavedText(walk, _tracker.Units)));
    }

    /// <summary>"31 min, 2.40 km, 3,200 steps"</summary>
    internal static string WalkSavedText(Walk walk, UnitPrefs units) =>
        $"{Fmt.Minutes(walk.ElapsedSec)}, {units.FormatDistance(walk.DistanceM)} {units.DistanceLabel}, {Fmt.Count(walk.Steps, "step")}";

    void OnGoalReached(DayTotals totals)
    {
        if (!_tracker.ClaimGoalToast())
            return;
        Show(Text(AppCommand.Open("Today"), "Daily goal reached",
            $"{Fmt.Steps(_tracker.DailyGoal)} steps today. Keep going or call it a day."));
    }

    /// <summary>Tells the user, once ever, that closing the window leaves the app running in the tray.</summary>
    public void ShowTrayHint()
    {
        if (_tracker.ClaimTrayHint())
            Show(TrayHint());
    }

    internal static ToastContentBuilder TrayHint() =>
        Text(AppCommand.Open(), "Under My Desk is still running",
            "It records your walks from the tray, which may be under ^ on the taskbar. Quit from the tray menu.");

    /// <summary>A toast with a title and a line of text; clicking it sends <paramref name="click"/>.</summary>
    internal static ToastContentBuilder Text(AppCommand click, string title, string body) =>
        click.AddTo(new ToastContentBuilder()).AddText(title).AddText(body);

    static void Show(ToastContentBuilder toast)
    {
        try
        {
            toast.Show();
        }
        catch (Exception ex)
        {
            Log.Write($"toast failed: {ex.Message}");
        }
    }
}

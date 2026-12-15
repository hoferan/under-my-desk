using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using UnderMyDesk.App.Services;
using UnderMyDesk.Core.Export;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Text;

namespace UnderMyDesk.App.ViewModels;

/// <summary>
/// One day of the chart. <paramref name="Reached"/> picks the Accent fill, otherwise Under; today is marked by its
/// label only. <paramref name="Tip"/> is also the bar's name for screen readers.
/// </summary>
public sealed record BarViewModel(
    DateOnly Day, string Label, string Value, double Height, bool Reached, bool IsToday, bool IsSelected, bool CanOpen,
    string Tip);

/// <summary>A total under the chart; <paramref name="Unit"/> follows the value in smaller text.</summary>
public sealed record TotalTile(string Label, string Value, string Unit = "");

/// <summary>
/// Chart, heading and totals of the History view, and the day opened from a bar. Call <see cref="Attach"/>/
/// <see cref="Detach"/> as the view shows and hides.
/// </summary>
public sealed partial class HistoryViewModel : ObservableObject
{
    /// <summary>Height the bars scale into; the rest of the 300 px plot holds the value labels.</summary>
    public const double BarArea = 260;
    public const double PlotHeight = 300;

    readonly TrackerService _tracker;
    readonly Func<DateTimeOffset, DateTimeOffset, IReadOnlyList<Walk>> _load;
    readonly DispatcherTimer _timer;
    bool _attached;
    bool _dirty;
    DateOnly? _shownToday;

    [ObservableProperty] bool _isWeek = true;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    Period _period;
    [ObservableProperty] string _heading = "";
    [ObservableProperty] string _subtitle = "";
    [ObservableProperty] IReadOnlyList<BarViewModel> _bars = [];
    [ObservableProperty] IReadOnlyList<TotalTile> _tiles = [];
    [ObservableProperty] double _goalTop;
    [ObservableProperty] double _goalLabelTop;
    [ObservableProperty] string _goalText = "";
    [ObservableProperty] Thickness _barMargin = new(12, 0, 12, 0);
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowChart))]
    bool _hasLoadError;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasExportMessage))]
    string _exportMessage = "";
    [ObservableProperty] bool _exportFailed;
    // The file the last export wrote, for Open folder.
    string? _exportedFile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDay))]
    DateOnly? _selectedDay;
    [ObservableProperty] string _dayHeading = "";
    [ObservableProperty] IReadOnlyList<TotalTile> _dayTiles = [];

    public HistoryViewModel(TrackerService tracker) : this(tracker, tracker.Repository.GetWalks)
    {
    }

    /// <summary>Tests pass a <paramref name="load"/> that fails.</summary>
    internal HistoryViewModel(TrackerService tracker, Func<DateTimeOffset, DateTimeOffset, IReadOnlyList<Walk>> load)
    {
        _tracker = tracker;
        _load = load;
        _period = Period.Containing(PeriodKind.Week, Today, Fmt.FirstDayOfWeek());
        DayWalks = new WalkListViewModel(tracker, tracker.Repository.Restore, OnDayChanged)
        {
            EmptyText = "No walks on this day.",
        };
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) =>
        {
            if (!_dirty)
                return;
            _dirty = false;
            Refresh();
        };
    }

    public bool IsMonth
    {
        get => !IsWeek;
        set => IsWeek = !value;
    }

    public bool HasExportMessage => ExportMessage.Length > 0;

    public bool ShowChart => !HasLoadError;

    public bool HasDay => SelectedDay is not null;

    /// <summary>The walks of the open day, with delete and Undo.</summary>
    public WalkListViewModel DayWalks { get; }

    public string PreviousName => IsWeek ? "Previous week" : "Previous month";

    public string NextName => IsWeek ? "Next week" : "Next month";

    // The tracker's today, so History and Today agree on the date.
    DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_tracker.Now, TimeZoneInfo.Local).DateTime);

    partial void OnIsWeekChanged(bool value)
    {
        OnPropertyChanged(nameof(IsMonth));
        OnPropertyChanged(nameof(PreviousName));
        OnPropertyChanged(nameof(NextName));
        Period = Period.Containing(value ? PeriodKind.Week : PeriodKind.Month, Today, Fmt.FirstDayOfWeek());
    }

    partial void OnPeriodChanged(Period value)
    {
        if (SelectedDay is { } day && !value.Contains(day))
            CloseDay();
        Refresh();
    }

    [RelayCommand]
    void Previous() => Period = Period.Previous();

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    void Next() => Period = Period.Next();

    bool CanGoNext() => Period.HasNext(Today);

    public void Attach()
    {
        if (_attached)
            return;
        _attached = true;
        _tracker.PropertyChanged += OnTrackerChanged;
        _dirty = false;
        Refresh();
        _timer.Start();
    }

    public void Detach()
    {
        if (!_attached)
            return;
        _attached = false;
        _tracker.PropertyChanged -= OnTrackerChanged;
        _timer.Stop();
        DayWalks.ForgetUndo();
    }

    void OnTrackerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TrackerService.Units))
            Refresh();
        else if (e.PropertyName == nameof(TrackerService.RegionalFormat))
            OnRegionalFormatChanged();
        else if (e.PropertyName is nameof(TrackerService.Today) or nameof(TrackerService.TodayWalks)
            or nameof(TrackerService.DailyGoal) or nameof(TrackerService.Day))
            _dirty = true;
    }

    // A shown week moves to the new first day of the week; it keeps today, or else its first day.
    void OnRegionalFormatChanged()
    {
        var anchor = Period.Contains(Today) ? Today : Period.First;
        var period = Period.Containing(Period.Kind, anchor, Fmt.FirstDayOfWeek());
        if (period == Period)
            Refresh();
        else
            Period = period;
    }

    public void Refresh()
    {
        var today = Today;
        // A view of the current period moves on with the calendar after midnight.
        if (_shownToday is { } shown && shown != today && Period.Contains(shown) && !Period.Contains(today))
        {
            _shownToday = today;
            Period = Period.Containing(Period.Kind, today, Fmt.FirstDayOfWeek());
            return;
        }
        _shownToday = today;
        NextCommand.NotifyCanExecuteChanged();

        var goal = Math.Max(1, _tracker.Settings.DailyStepGoal);
        var (first, last) = (Period.First, Period.Last);
        var isCurrent = Period.Contains(today);

        if (LoadWalks(first, last) is not { } walks)
        {
            HasLoadError = true;
            if (HasDay)
                CloseDay();
            return;
        }
        HasLoadError = false;
        var days = StatsCalculator.Days(walks, first, last, TimeZoneInfo.Local);

        var max = ChartMax(goal, days.Max(d => d.Steps));
        var bars = new List<BarViewModel>();
        for (var i = 0; i < days.Count; i++)
        {
            var d = days[i];
            var isToday = d.Day == today;
            var future = d.Day > today;
            var label = IsWeek
                ? d.Day.ToString("ddd", CultureInfo.InvariantCulture)
                : i % 3 == 0 || isToday ? d.Day.Day.ToString(CultureInfo.CurrentCulture) : "";
            bars.Add(new BarViewModel(
                d.Day,
                label,
                IsWeek && !future && d.Steps > 0 ? Fmt.Steps(d.Steps) : "",
                d.Steps > 0 ? Math.Round(Math.Min(d.Steps, max) / (double)max * BarArea) : 0,
                d.Steps >= goal,
                isToday,
                d.Day == SelectedDay,
                !future,
                BarName(d, goal, future)));
        }
        Bars = bars;
        BarMargin = new Thickness(IsWeek ? 12 : 2, 0, IsWeek ? 12 : 2, 0);

        GoalTop = PlotHeight - Math.Round(goal / (double)max * BarArea);
        GoalLabelTop = GoalTop - 20;
        GoalText = $"Goal {Fmt.Steps(goal)}";

        Heading = Title(Period, today);
        var walking = days.Count(d => d.WalkCount > 0);
        var reached = days.Count(d => d.WalkCount > 0 && d.Steps >= goal);
        Subtitle = walking == 0 ? "No walks" : $"Goal reached on {reached} of {Fmt.Count(walking, "walking day")}";

        var steps = days.Sum(d => d.Steps);
        var units = _tracker.Units;
        var distance = new TotalTile("Distance", units.FormatDistance(days.Sum(d => d.DistanceM), decimals: 1),
            units.DistanceLabel);
        var time = Fmt.Hours(days.Sum(d => d.ElapsedSec));
        var stepsLabel = $"Steps {(isCurrent ? "this" : "that")} {(IsWeek ? "week" : "month")}";
        Tiles = IsWeek
            ?
            [
                new(stepsLabel, Fmt.Steps(steps)),
                distance,
                new("Time", time),
                new("Per walking day", Fmt.Steps(walking == 0 ? 0 : (int)Math.Round(steps / (double)walking)))
            ]
            :
            [
                new(stepsLabel, Fmt.Steps(steps)),
                distance,
                new("Time", time),
                new("Walking days", Fmt.Steps(walking))
            ];

        if (SelectedDay is { } open)
            LoadDay(open, walks);
    }

    /// <summary>"Fri 4 Dec: 4,500 steps, goal not reached", "Sat 5 Dec: no walks"; only the date for a future day.</summary>
    internal static string BarName(DayTotals day, int goal, bool future)
    {
        var name = Fmt.ShortDay(day.Day);
        if (future)
            return name;
        if (day.WalkCount == 0)
            return $"{name}: no walks";
        return $"{name}: {Fmt.Count(day.Steps, "step")}, {(day.Steps >= goal ? "goal reached" : "goal not reached")}";
    }

    [RelayCommand]
    void OpenDay(BarViewModel? bar)
    {
        if (bar is not { CanOpen: true })
            return;
        if (bar.Day != SelectedDay)
            DayWalks.ForgetUndo();
        SelectedDay = bar.Day;
        Refresh();
    }

    [RelayCommand]
    void CloseDay()
    {
        DayWalks.ForgetUndo();
        SelectedDay = null;
        DayTiles = [];
        DayWalks.Sync([], _tracker.Units);
        Bars = Bars.Select(b => b with { IsSelected = false }).ToList();
    }

    // After a delete or an undo: the bars, the tiles, Today and the overlay all change.
    void OnDayChanged()
    {
        _tracker.ReloadToday();
        Refresh();
    }

    void LoadDay(DateOnly day, IReadOnlyList<Walk> periodWalks)
    {
        var walks = periodWalks.Where(w => DateOnly.FromDateTime(w.StartedAt.ToLocalTime().DateTime) == day).ToList();
        var totals = StatsCalculator.Days(walks, day, day, TimeZoneInfo.Local)[0];
        var units = _tracker.Units;
        DayHeading = Fmt.LongDay(day, withYear: day.Year != Today.Year);
        DayTiles =
        [
            new("Steps", Fmt.Steps(totals.Steps)),
            new("Time", Fmt.Hours(totals.ElapsedSec)),
            new("Distance", units.FormatDistance(totals.DistanceM), units.DistanceLabel),
            new("Energy", units.FormatEnergy(totals.Kcal), units.EnergyLabel),
        ];
        DayWalks.Sync(walks, units);
    }

    /// <summary>
    /// "This week, 30 Nov to 6 Dec", "Last week, ...", "23 Nov to 29 Nov 2025" or "November 2026", with the day and
    /// month in the order of the regional format.
    /// </summary>
    public static string Title(Period period, DateOnly today)
    {
        if (period.Kind == PeriodKind.Month)
            return Fmt.MonthYear(period.First);
        // A week starts on its first day, so the current week is found with the same first day.
        var current = Period.Containing(PeriodKind.Week, today, period.First.DayOfWeek);
        var (first, last) = (period.First, period.Last);
        var bothYears = first.Year != last.Year;
        string Range(bool year) => $"{Fmt.DayMonth(first, bothYears)} to {Fmt.DayMonth(last, bothYears || year)}";
        if (period == current)
            return $"This week, {Range(false)}";
        if (period == current.Previous())
            return $"Last week, {Range(false)}";
        return Range(last.Year != today.Year);
    }

    /// <summary>The larger of goal x 1.2 and the best day, rounded up to the next 1,000.</summary>
    public static int ChartMax(int goal, int maxDaySteps) =>
        (int)Math.Ceiling(Math.Max(goal * 1.2, maxDaySteps) / 1000.0) * 1000;

    /// <summary>The walks of first..last with the open walk, or null when the database can't be read.</summary>
    List<Walk>? LoadWalks(DateOnly first, DateOnly last)
    {
        IReadOnlyList<Walk> saved;
        try
        {
            saved = _load(TrackerService.LocalMidnightUtc(first), TrackerService.LocalMidnightUtc(last.AddDays(1)));
        }
        catch (Exception ex)
        {
            Log.Write($"loading history failed: {ex}");
            return null;
        }

        return WalkMerge.WithOpenWalk(saved, _tracker.CurrentWalk, first, last, TimeZoneInfo.Local).ToList();
    }

    [RelayCommand]
    void TryAgain() => Refresh();

    [RelayCommand]
    void OpenDataFolder() => Shell.OpenDataFolder();

    [RelayCommand]
    void Export()
    {
        DismissExport();
        var dialog = new SaveFileDialog
        {
            FileName = "under-my-desk-walks.csv",
            Filter = "CSV files (*.csv)|*.csv",
            DefaultExt = ".csv"
        };
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        if ((owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) != true)
            return;
        ExportTo(dialog.FileName);
    }

    /// <summary>Writes all walks to <paramref name="path"/> and says how it went in <see cref="ExportMessage"/>.</summary>
    internal void ExportTo(string path)
    {
        DismissExport();
        try
        {
            var all = _load(new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero), DateTimeOffset.UtcNow.AddDays(1));
            File.WriteAllText(path, CsvExporter.ToCsv(all, TimeZoneInfo.Local), new UTF8Encoding(false));
            _exportedFile = path;
            ExportMessage = $"Exported {Fmt.Count(all.Count, "walk")} to {Path.GetFileName(path)}.";
        }
        catch (Exception ex)
        {
            Log.Write($"csv export failed: {ex}");
            ExportFailed = true;
            ExportMessage = "The export failed. Check that the file isn't open in another app and that you can write to the folder.";
        }
    }

    [RelayCommand]
    void OpenExportFolder()
    {
        if (_exportedFile is { } file)
            Shell.ShowFile(file);
    }

    [RelayCommand]
    void DismissExport()
    {
        ExportMessage = "";
        ExportFailed = false;
        _exportedFile = null;
    }
}
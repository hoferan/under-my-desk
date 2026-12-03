using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Appearance;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Text;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.ViewModels;

/// <summary>
/// The welcome screen on the first start: choose a pad, then the goal, toggles, units and appearance. Nothing is
/// stored until Finish, except that Skip marks the setup as done. A chosen appearance applies at once, as a preview.
/// </summary>
public sealed partial class WelcomeViewModel : PreferencesViewModel, IDisposable
{
    readonly AppSettings _settings;
    readonly PadService _pads;
    readonly Func<bool> _save;
    readonly Action<ThemeMode> _showTheme;
    UnitPrefs _units;
    ThemeMode _theme;
    bool _done;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPadStep), nameof(IsPreferencesStep), nameof(StepText))]
    int _step = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGoalValid), nameof(GoalHint))]
    [NotifyCanExecuteChangedFor(nameof(FinishCommand))]
    string _goalText;

    [ObservableProperty] bool _startWithWindows;
    [ObservableProperty] bool _showOverlay;
    [ObservableProperty] bool _hasSaveError;

    /// <param name="save">Writes the settings file; used by Skip. Finish saves through <paramref name="pads"/>.</param>
    /// <param name="showTheme">Applies a theme to the open windows, such as <c>ThemeWatcher.Mode</c>.</param>
    public WelcomeViewModel(AppSettings settings, PadService pads, Func<bool> save, Action<ThemeMode> showTheme)
    {
        _settings = settings;
        _pads = pads;
        _save = save;
        _showTheme = showTheme;
        _units = settings.Units;
        _theme = settings.Theme;
        _goalText = Fmt.Steps(settings.DailyStepGoal);
        _startWithWindows = settings.StartWithWindows;
        _showOverlay = settings.ShowOverlay;
        Scan.PropertyChanged += OnScanChanged;
    }

    public PadScanViewModel Scan { get; } = new();

    public bool IsPadStep => Step == 1;

    public bool IsPreferencesStep => Step == 2;

    public string StepText => $"{Step} of 2";

    public bool IsGoalValid => StepGoal.TryParse(GoalText, out _);

    public string GoalHint => GoalInput.Hint(IsGoalValid);

    /// <summary>True once Finish saved the settings; false after a skip.</summary>
    public bool Finished { get; private set; }

    /// <summary>Raised once, after Finish or Skip, when the window should close.</summary>
    public event Action? Done;

    protected override UnitPrefs CurrentUnits => _units;

    protected override void ApplyUnits(UnitPrefs units)
    {
        _units = units;
        RaiseUnitsChanged();
    }

    protected override ThemeMode CurrentTheme => _theme;

    protected override void ApplyTheme(ThemeMode theme)
    {
        _theme = theme;
        _showTheme(theme);
        RaiseThemeChanged();
    }

    void OnScanChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PadScanViewModel.HasSelection))
            NextCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    void Next() => Step = 2;

    bool CanGoNext() => Scan.HasSelection;

    [RelayCommand]
    void Back()
    {
        HasSaveError = false;
        Step = 1;
    }

    /// <summary>Stores everything and adds the pad in one save. A failed save leaves the settings as they were.</summary>
    [RelayCommand(CanExecute = nameof(IsGoalValid))]
    void Finish()
    {
        if (_done || Scan.Selected is not { } pad || !StepGoal.TryParse(GoalText, out var goal))
            return;
        var before = (_settings.DailyStepGoal, _settings.StartWithWindows, _settings.ShowOverlay, _settings.Units,
            _settings.Theme, _settings.SetupDone);
        _settings.DailyStepGoal = goal;
        _settings.StartWithWindows = StartWithWindows;
        _settings.ShowOverlay = ShowOverlay;
        _settings.Units = _units;
        _settings.Theme = _theme;
        _settings.SetupDone = true;
        var saved = _pads.Find(pad.Address) is null ? _pads.AddPad(pad.Ad) : _save();
        if (!saved)
        {
            (_settings.DailyStepGoal, _settings.StartWithWindows, _settings.ShowOverlay, _settings.Units,
                _settings.Theme, _settings.SetupDone) = before;
            HasSaveError = true;
            return;
        }
        Log.Write($"welcome finished with pad {KnownPads.FormatAddress(pad.Address)}");
        Finished = true;
        Close();
    }

    /// <summary>Keeps the settings as they were, without a pad, and drops the appearance shown so far.</summary>
    [RelayCommand]
    void Skip()
    {
        if (_done)
            return;
        if (_theme != _settings.Theme)
            _showTheme(_settings.Theme);
        _settings.SetupDone = true;
        // A failed save is logged; the welcome then shows again on the next start.
        _save();
        Log.Write("welcome skipped");
        Close();
    }

    void Close()
    {
        _done = true;
        Scan.Dispose();
        Done?.Invoke();
    }

    public void Dispose()
    {
        Scan.PropertyChanged -= OnScanChanged;
        Scan.Dispose();
    }
}

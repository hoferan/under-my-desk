using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Appearance;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.ViewModels;

/// <summary>
/// The appearance, the units and the pad list in Settings. The rest of Settings is still code-behind. Call
/// <see cref="Attach"/>/<see cref="Detach"/> as the view shows and hides.
/// </summary>
public sealed partial class SettingsViewModel : PreferencesViewModel
{
    static readonly TimeSpan HighlightTime = TimeSpan.FromSeconds(3);
    static readonly TimeSpan UndoTime = TimeSpan.FromSeconds(6);

    readonly TrackerService _tracker;
    readonly PadService _pads;
    readonly Func<PadAdvertisement?> _pickPad;
    readonly DispatcherTimer _highlightTimer;
    readonly DispatcherTimer _undoTimer;
    (PadEntry Pad, int Index)? _removed;
    bool _attached;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoPads))]
    bool _hasPads;

    [ObservableProperty] bool _canUndoRemove;

    [ObservableProperty] bool _hasAddError;

    /// <param name="pickPad">Shows the pad picker; returns the chosen pad, or null when it was cancelled.</param>
    public SettingsViewModel(TrackerService tracker, Func<PadAdvertisement?> pickPad)
    {
        _tracker = tracker;
        _pads = tracker.Pads;
        _pickPad = pickPad;
        _highlightTimer = new DispatcherTimer { Interval = HighlightTime };
        _highlightTimer.Tick += (_, _) => ClearHighlight();
        _undoTimer = new DispatcherTimer { Interval = UndoTime };
        _undoTimer.Tick += (_, _) => ForgetRemoved();
        Sync();
    }

    public ObservableCollection<PadRowViewModel> Rows { get; } = [];

    public bool NoPads => !HasPads;

    protected override UnitPrefs CurrentUnits => _tracker.Units;

    protected override void ApplyUnits(UnitPrefs units) => _tracker.SetUnits(units);

    protected override ThemeMode CurrentTheme => _tracker.Theme;

    protected override void ApplyTheme(ThemeMode theme) => _tracker.SetTheme(theme);

    public void Attach()
    {
        if (_attached)
            return;
        _attached = true;
        _pads.PropertyChanged += OnPadsChanged;
        _tracker.PropertyChanged += OnTrackerChanged;
        Sync();
        RaiseUnitsChanged();
        RaiseThemeChanged();
    }

    public void Detach()
    {
        if (!_attached)
            return;
        _attached = false;
        _pads.PropertyChanged -= OnPadsChanged;
        _tracker.PropertyChanged -= OnTrackerChanged;
        foreach (var row in Rows)
            row.IsRenaming = false;
        ClearHighlight();
        ForgetRemoved();
        HasAddError = false;
    }

    void OnPadsChanged(object? sender, PropertyChangedEventArgs e) => Sync();

    void OnTrackerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TrackerService.Units))
            RaiseUnitsChanged();
        else if (e.PropertyName == nameof(TrackerService.Theme))
            RaiseThemeChanged();
    }

    // Keeps row objects by address, so focus and a rename in progress survive.
    void Sync()
    {
        var pads = _pads.Pads;
        var connected = _pads.ConnectedPad?.Address;
        var unsupported = _pads.UnsupportedPad?.Address;
        for (var i = Rows.Count - 1; i >= 0; i--)
        {
            if (!pads.Any(p => p.Address == Rows[i].Address))
                Rows.RemoveAt(i);
        }
        for (var i = 0; i < pads.Count; i++)
        {
            var pad = pads[i];
            var row = Rows.FirstOrDefault(r => r.Address == pad.Address);
            if (row is null)
            {
                row = new PadRowViewModel(this, pad);
                Rows.Insert(i, row);
            }
            else if (Rows.IndexOf(row) != i)
            {
                Rows.Move(Rows.IndexOf(row), i);
            }
            row.Update(pad, pad.Address == connected, pad.Address == unsupported);
        }
        HasPads = Rows.Count > 0;
    }

    /// <summary>Opens the picker. A pad already in the list is only highlighted.</summary>
    [RelayCommand]
    void AddPad()
    {
        if (_pickPad() is not { } ad)
            return;
        var known = _pads.Find(ad.Address) is not null;
        HasAddError = !_pads.AddPad(ad);
        Sync();
        if (known)
            Highlight(Rows.First(r => r.Address == ad.Address));
    }

    void Highlight(PadRowViewModel row)
    {
        ClearHighlight();
        row.IsHighlighted = true;
        _highlightTimer.Start();
    }

    void ClearHighlight()
    {
        _highlightTimer.Stop();
        foreach (var row in Rows)
            row.IsHighlighted = false;
    }

    internal void StartRename(PadRowViewModel row)
    {
        foreach (var other in Rows.Where(r => r.IsRenaming && r != row))
            CommitRename(other);
        row.EditName = row.CustomName ?? "";
        row.IsRenaming = true;
    }

    /// <summary>Saves the typed name. An empty box goes back to the automatic name.</summary>
    internal void CommitRename(PadRowViewModel row)
    {
        if (!row.IsRenaming)
            return;
        row.IsRenaming = false;
        _pads.RenamePad(row.Address, row.EditName);
        Sync();
    }

    internal void CancelRename(PadRowViewModel row) => row.IsRenaming = false;

    internal void SetConsoleUnit(PadRowViewModel row, DistanceUnit unit)
    {
        _pads.SetConsoleUnit(row.Address, unit);
        Sync();
    }

    /// <summary>Removes the pad. For a few seconds Undo brings it back with its name and details.</summary>
    internal void Remove(PadRowViewModel row)
    {
        row.IsRenaming = false;
        if (_pads.Find(row.Address) is not { } pad)
            return;
        var index = _pads.Pads.ToList().IndexOf(pad);
        _pads.RemovePad(row.Address);
        Sync();
        _removed = (pad, index);
        CanUndoRemove = true;
        _undoTimer.Stop();
        _undoTimer.Start();
    }

    [RelayCommand]
    void UndoRemove()
    {
        if (_removed is not { } removed)
            return;
        ForgetRemoved();
        _pads.RestorePad(removed.Pad, removed.Index);
        Sync();
    }

    void ForgetRemoved()
    {
        _undoTimer.Stop();
        _removed = null;
        CanUndoRemove = false;
    }
}

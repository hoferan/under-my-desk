using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UnderMyDesk.App.Services;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.ViewModels;

/// <summary>
/// The walk table of Today and of a day in History: its rows, and delete with Undo. The owner passes the walks in
/// with <see cref="Sync"/> and reloads them when <c>changed</c> runs after a delete or an undo.
/// </summary>
public sealed partial class WalkListViewModel : ObservableObject
{
    static readonly TimeSpan UndoTime = TimeSpan.FromSeconds(6);

    readonly TrackerService _tracker;
    readonly Func<Walk, IReadOnlyList<Sample>, long> _restore;
    readonly Action _changed;
    readonly DispatcherTimer _undoTimer;
    IReadOnlyList<Walk> _walks = [];
    (Walk Walk, IReadOnlyList<Sample> Samples)? _deleted;

    [ObservableProperty] string _distanceLabel = "";
    [ObservableProperty] string _energyLabel = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmptyText))]
    bool _isEmpty = true;
    [ObservableProperty] bool _canUndo;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UndoMessage))]
    bool _hasUndoError;

    public WalkListViewModel(TrackerService tracker, Func<Walk, IReadOnlyList<Sample>, long> restore, Action changed)
    {
        _tracker = tracker;
        _restore = restore;
        _changed = changed;
        _undoTimer = new DispatcherTimer { Interval = UndoTime };
        _undoTimer.Tick += (_, _) => ForgetUndo();
    }

    public ObservableCollection<WalkRowViewModel> Rows { get; } = [];

    /// <summary>Shown in place of the rows when there are none; empty shows nothing.</summary>
    public string EmptyText { get; init; } = "";

    public bool ShowEmptyText => IsEmpty && EmptyText.Length > 0;

    public string UndoMessage => HasUndoError ? "Couldn't restore the walk. Try Undo again." : "Walk deleted.";

    /// <summary>
    /// Shows <paramref name="walks"/>; rows of the same walks are updated in place. With
    /// <paramref name="connectionLost"/> the open walk reads "connection lost" instead of "walking".
    /// </summary>
    public void Sync(IReadOnlyList<Walk> walks, UnitPrefs units, bool connectionLost = false)
    {
        _walks = walks;
        DistanceLabel = $"Distance ({units.DistanceLabel})";
        EnergyLabel = $"Energy ({units.EnergyLabel})";
        IsEmpty = walks.Count == 0;

        var sameShape = Rows.Count == walks.Count;
        for (var i = 0; sameShape && i < walks.Count; i++)
            sameShape = Rows[i].Id == walks[i].Id;
        if (sameShape)
        {
            for (var i = 0; i < walks.Count; i++)
                Rows[i].Update(walks[i], units, connectionLost);
            return;
        }
        Rows.Clear();
        foreach (var walk in walks)
            Rows.Add(new WalkRowViewModel(walk, units, connectionLost));
    }

    [RelayCommand]
    void Delete(WalkRowViewModel? row)
    {
        if (row is not { CanDelete: true } || _walks.FirstOrDefault(w => w.Id == row.Id) is not { } walk)
            return;
        try
        {
            var samples = _tracker.Repository.GetSamples(walk.Id, DateTimeOffset.MinValue);
            _tracker.Repository.Delete(walk.Id);
            _deleted = (walk, samples);
            HasUndoError = false;
            CanUndo = true;
            _undoTimer.Stop();
            _undoTimer.Start();
        }
        catch (Exception ex)
        {
            Log.Write($"deleting walk {walk.Id} failed: {ex}");
        }
        _changed();
    }

    [RelayCommand]
    void Undo()
    {
        if (_deleted is not { } deleted)
            return;
        try
        {
            _restore(deleted.Walk, deleted.Samples);
            ForgetUndo();
        }
        catch (Exception ex)
        {
            Log.Write($"restoring walk {deleted.Walk.Id} failed: {ex}");
            // The bar stays until the next try or until the view hides.
            _undoTimer.Stop();
            HasUndoError = true;
        }
        _changed();
    }

    /// <summary>The walk is already gone from the database; this only drops the chance to bring it back.</summary>
    public void ForgetUndo()
    {
        _undoTimer.Stop();
        _deleted = null;
        CanUndo = false;
        HasUndoError = false;
    }
}

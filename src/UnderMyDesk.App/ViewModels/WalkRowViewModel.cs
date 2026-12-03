using CommunityToolkit.Mvvm.ComponentModel;
using UnderMyDesk.Core.Sessions;
using UnderMyDesk.Core.Text;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.ViewModels;

/// <summary>One row of the walk list; updated in place while the walk is open so hover and focus survive.</summary>
public sealed partial class WalkRowViewModel : ObservableObject
{
    [ObservableProperty] string _range = "";
    [ObservableProperty] string _duration = "";
    [ObservableProperty] string _distance = "";
    [ObservableProperty] string _steps = "";
    [ObservableProperty] string _energy = "";
    [ObservableProperty] bool _canDelete;

    public WalkRowViewModel(Walk walk, UnitPrefs units, bool connectionLost = false)
    {
        Id = walk.Id;
        Update(walk, units, connectionLost);
    }

    public long Id { get; }

    public string DeleteName => $"Delete walk {Range}";

    public void Update(Walk walk, UnitPrefs units, bool connectionLost = false)
    {
        Range = RangeText(walk, connectionLost);
        Duration = Fmt.Duration(walk.ElapsedSec);
        Distance = units.FormatDistance(walk.DistanceM);
        Steps = Fmt.Steps(walk.Steps);
        Energy = units.FormatEnergy(walk.Kcal);
        // The tracker rewrites the open walk, so deleting it would only bring it back.
        CanDelete = walk.EndedAt is not null && walk.Id != 0;
        OnPropertyChanged(nameof(DeleteName));
    }

    /// <summary>"09:05 to 09:47", or for the open walk "10:20, walking" or "10:20, connection lost".</summary>
    public static string RangeText(Walk walk, bool connectionLost = false)
    {
        var start = Fmt.Time(walk.StartedAt.ToLocalTime().DateTime);
        if (walk.EndedAt is { } end)
            return $"{start} to {Fmt.Time(end.ToLocalTime().DateTime)}";
        return connectionLost ? $"{start}, connection lost" : $"{start}, walking";
    }
}

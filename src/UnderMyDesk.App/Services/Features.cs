using CommunityToolkit.Mvvm.ComponentModel;
using UnderMyDesk.Core.Features;

namespace UnderMyDesk.App.Services;

/// <summary>
/// The experimental feature switches of Settings. Features ask <see cref="IsOn"/>; the stored choice lives in the
/// settings of the tracker.
/// </summary>
public sealed class Features : ObservableObject
{
    readonly TrackerService _tracker;
    readonly IReadOnlyList<FeatureFlag> _flags;
    readonly string _version;

    public Features(TrackerService tracker, IReadOnlyList<FeatureFlag> flags, string version)
    {
        _tracker = tracker;
        _flags = flags;
        _version = version;
        Listed = FeatureFlags.Listed(flags, version);
    }

    /// <summary>The flags Settings shows in this build.</summary>
    public IReadOnlyList<FeatureFlag> Listed { get; }

    /// <summary>Raised after any switch changes.</summary>
    public event EventHandler? Changed;

    public bool All => _tracker.Settings.ExperimentalAll;

    // A null from a hand-edited file counts as empty.
    IReadOnlyList<string> On => _tracker.Settings.ExperimentalOn ?? [];

    /// <summary>Whether the feature runs: switched on itself or through "all", and listed in this build.</summary>
    public bool IsOn(string id) =>
        _flags.FirstOrDefault(flag => flag.Id == id) is { } known
        && FeatureFlags.IsOn(known, _version, All, On);

    /// <summary>Whether its own switch is on, whatever "all" says.</summary>
    public bool IsSwitchedOn(string id) => On.Contains(id, StringComparer.Ordinal);

    public void SetAll(bool on)
    {
        if (All == on)
            return;
        _tracker.SetExperimentalAll(on);
        Raise();
    }

    public void Set(string id, bool on)
    {
        if (IsSwitchedOn(id) == on)
            return;
        // Other ids stay, also those this build does not know.
        var ids = on ? [.. On, id] : On.Where(other => other != id).ToList();
        _tracker.SetExperimentalOn(ids);
        Raise();
    }

    void Raise()
    {
        OnPropertyChanged(string.Empty);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

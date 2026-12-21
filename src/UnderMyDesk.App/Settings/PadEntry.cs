using System.Text.Json.Serialization;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.Settings;

/// <summary>A pad the app connects to. Immutable: a change replaces the entry in <see cref="AppSettings.Pads"/>.</summary>
public sealed record PadEntry(ulong Address)
{
    /// <summary>"fff0". Null until the pad first connects; the pad's services decide then.</summary>
    public string? ProtocolId { get; init; }

    /// <summary>The name the pad advertised in the scan, such as "URTM028".</summary>
    public string? LocalName { get; init; }

    // From the pad's 0x180A service. Null until the pad first connects.
    public string? Manufacturer { get; init; }
    public string? Model { get; init; }
    public string? Firmware { get; init; }

    /// <summary>The user's name for the pad, such as "Office". Null means the automatic name.</summary>
    public string? CustomName { get; init; }

    /// <summary>
    /// What the pad's console is set to. Some pads send speed and distance in that unit. Null until the pad first
    /// connects, which saves <see cref="RegionConsoleUnit"/>; the user can change it in Settings.
    /// </summary>
    public DistanceUnit? ConsoleUnit { get; init; }

    /// <summary>The unit to read the pad's frames in: <see cref="ConsoleUnit"/>, else <see cref="RegionConsoleUnit"/>.</summary>
    [JsonIgnore]
    public DistanceUnit EffectiveConsoleUnit => ConsoleUnit ?? RegionConsoleUnit;

    static readonly Lazy<DistanceUnit> Region = new(() => HomeRegion.IsMetric ? DistanceUnit.Kilometre : DistanceUnit.Mile);

    /// <summary>Kilometres where the Windows home location uses the metric system, else miles. Read once per run.</summary>
    public static DistanceUnit RegionConsoleUnit => Region.Value;

    /// <summary>The custom name, else <see cref="AutomaticName"/>.</summary>
    [JsonIgnore]
    public string DisplayName => KnownPads.DisplayName(CustomName, Manufacturer, Model, LocalName);

    /// <summary>"UREVO SpaceWalk E3S", or the best name known so far.</summary>
    [JsonIgnore]
    public string AutomaticName => KnownPads.DisplayName(null, Manufacturer, Model, LocalName);

    /// <summary>"URTM028 · 54:50:00:27:44:06"</summary>
    [JsonIgnore]
    public string Details => KnownPads.Details(Address, Model, LocalName);

    /// <summary>The protocol to try first on connect.</summary>
    [JsonIgnore]
    public IPadProtocol? PreferredProtocol => PadProtocols.Preferred(ProtocolId, Model, LocalName);
}

using UnderMyDesk.Core.Text;

namespace UnderMyDesk.Core.Pads;

/// <summary>Whether this PC can use Bluetooth LE right now.</summary>
public enum BluetoothState
{
    /// <summary>Not checked yet, or Windows didn't say. Treated like <see cref="On"/>.</summary>
    Unknown,
    On,
    /// <summary>The radio is switched off.</summary>
    Off,
    /// <summary>No adapter, or one without Bluetooth LE.</summary>
    Unavailable,
}

/// <summary>Where the app stands with the pads, as the user sees it.</summary>
public enum PadState
{
    NoPad,
    BluetoothUnavailable,
    BluetoothOff,
    Looking,
    Connected,
    Unsupported,
    /// <summary>A walk is open but its pad is gone.</summary>
    ConnectionLost,
}

/// <summary>What the user can do about the state.</summary>
public enum PadAction
{
    None,
    /// <summary>Settings &gt; Pads.</summary>
    AddPad,
    /// <summary>ms-settings:bluetooth.</summary>
    OpenBluetoothSettings,
    /// <summary>The page in the docs on supporting another pad.</summary>
    HowToAddPad,
}

/// <param name="PadCount">How many pads the user has added.</param>
/// <param name="PadName">
/// The pad in question: the connected one, else the one of the open walk, the unsupported one or the only one. Empty
/// when several pads are known and none of these applies.
/// </param>
/// <param name="Connected">A pad is connected and sending frames.</param>
/// <param name="Unsupported">A pad connected but speaks no known protocol.</param>
/// <param name="WalkOpen">A walk is open.</param>
/// <param name="Walking">The belt is running.</param>
/// <param name="WalkEndsAt">Local time at which the open walk ends if no activity comes in.</param>
public sealed record PadFacts(
    int PadCount,
    string PadName,
    BluetoothState Bluetooth,
    bool Connected,
    bool Unsupported = false,
    bool WalkOpen = false,
    bool Walking = false,
    TimeOnly? WalkEndsAt = null);

/// <param name="Text">One or two sentences for the Today view.</param>
/// <param name="Short">A few words for the tray and taskbar tooltips.</param>
public sealed record PadStateMessage(PadState State, string Text, string Short, PadAction Action);

/// <summary>Turns what is known about Bluetooth, the pads and the walk into a state and the words for it.</summary>
public static class PadStateText
{
    public static PadState State(PadFacts facts)
    {
        if (facts.Connected)
            return PadState.Connected;
        if (facts.WalkOpen)
            return PadState.ConnectionLost;
        return facts.Bluetooth switch
        {
            BluetoothState.Unavailable => PadState.BluetoothUnavailable,
            BluetoothState.Off => PadState.BluetoothOff,
            _ when facts.PadCount == 0 => PadState.NoPad,
            _ when facts.Unsupported => PadState.Unsupported,
            _ => PadState.Looking,
        };
    }

    public static PadStateMessage Describe(PadFacts facts)
    {
        var name = facts.PadName;
        var named = name.Length > 0;
        return State(facts) switch
        {
            PadState.Connected when facts.Walking =>
                new(PadState.Connected, $"Walking on {name}.", $"Walking on {name}", PadAction.None),
            PadState.Connected =>
                new(PadState.Connected, $"{name} is connected. Start the belt to begin a walk.", $"{name} is connected",
                    PadAction.None),
            PadState.ConnectionLost => ConnectionLost(facts),
            PadState.BluetoothUnavailable =>
                new(PadState.BluetoothUnavailable, "This PC has no Bluetooth LE.", "No Bluetooth LE", PadAction.None),
            PadState.BluetoothOff =>
                new(PadState.BluetoothOff, "Bluetooth is off.", "Bluetooth is off", PadAction.OpenBluetoothSettings),
            PadState.NoPad => new(PadState.NoPad, "No pad yet.", "No pad yet", PadAction.AddPad),
            PadState.Unsupported => named
                ? new(PadState.Unsupported, $"{name} isn't supported yet.", $"{name} isn't supported yet",
                    PadAction.HowToAddPad)
                : new(PadState.Unsupported, "This pad isn't supported yet.", "Pad not supported yet",
                    PadAction.HowToAddPad),
            _ => named
                ? new(PadState.Looking, $"Looking for {name}. Is the pad on? If its phone app is open, close it.",
                    $"Looking for {name}", PadAction.None)
                : new(PadState.Looking, "Looking for your pads. Is one of them on? If its phone app is open, close it.",
                    "Looking for your pads", PadAction.None),
        };
    }

    static PadStateMessage ConnectionLost(PadFacts facts)
    {
        var pad = facts.PadName.Length > 0 ? facts.PadName : "the pad";
        var ends = facts.WalkEndsAt is { } at
            ? $"The walk ends at {Fmt.Time(at)} unless {pad} comes back."
            : $"The walk ends 10 minutes after your last step unless {pad} comes back.";
        return facts.Bluetooth == BluetoothState.Off
            ? new(PadState.ConnectionLost, $"Bluetooth is off. {ends}", "Connection lost", PadAction.OpenBluetoothSettings)
            : new(PadState.ConnectionLost, ends, "Connection lost", PadAction.None);
    }

    /// <summary>The button text for an action; empty for <see cref="PadAction.None"/>.</summary>
    public static string ActionText(PadAction action) => action switch
    {
        PadAction.AddPad => "Add pad",
        PadAction.OpenBluetoothSettings => "Open Bluetooth settings",
        PadAction.HowToAddPad => "How to add a pad",
        _ => "",
    };

    /// <summary>Why a scan can't run, or null when Bluetooth looks usable.</summary>
    public static string? ScanProblem(BluetoothState bluetooth) => bluetooth switch
    {
        BluetoothState.Unavailable => "This PC has no Bluetooth LE.",
        BluetoothState.Off => "Bluetooth is off. Turn it on to find your pad.",
        _ => null,
    };
}

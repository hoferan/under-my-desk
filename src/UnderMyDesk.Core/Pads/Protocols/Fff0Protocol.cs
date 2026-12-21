using UnderMyDesk.Core.Units;

namespace UnderMyDesk.Core.Pads.Protocols;

/// <summary>
/// UREVO pads on service 0xFFF0: status frames on FFF1, a two-frame handshake on FFF2. See docs/protocols/fff0.md.
/// </summary>
public sealed class Fff0Protocol : IPadProtocol
{
    public static readonly Fff0Protocol Instance = new();

    const int CounterFrameMinLength = 18;

    Fff0Protocol()
    {
    }

    public string Id => "fff0";
    public Guid Service { get; } = BluetoothUuid.FromShortId(0xFFF0);
    public Guid Notify { get; } = BluetoothUuid.FromShortId(0xFFF1);
    public Guid? Write { get; } = BluetoothUuid.FromShortId(0xFFF2);

    public bool UsesConsoleUnit => true;

    public IReadOnlyList<byte[]> Handshake =>
    [
        [0x02, 0x51, 0x0B, 0x03],
        [0x02, 0x50, 0x03, 0x09, 0x03],
    ];

    // In a passive scan the URTM028 sends no name and only FTMS, so FTMS alone is enough to list a device.
    public bool IsAdvertisedBy(PadAdvertisement ad) =>
        ad.LocalName.StartsWith("URTM", StringComparison.OrdinalIgnoreCase)
        || ad.ServiceUuids.Contains(Service)
        || ad.ServiceUuids.Contains(BluetoothUuid.Ftms);

    public PadFrame? Decode(ReadOnlySpan<byte> data, DistanceUnit consoleUnit)
    {
        if (data.Length < 6 || data[0] != 0x02 || data[1] != 0x51 || data[^1] != 0x03)
            return null;

        var status = data[2] switch
        {
            0x00 => PadStatus.Idle,
            0x01 => PadStatus.Stopped,
            0x02 => PadStatus.Countdown,
            0x03 => PadStatus.Running,
            0x04 => PadStatus.Pausing,
            0x0A => PadStatus.Paused,
            _ => PadStatus.Unknown,
        };

        if (data.Length < CounterFrameMinLength)
            return new PadFrame(status, null, null, null, null, null);

        // Speed and distance come in the console's unit: 0.1 km/h and 0.01 km, or 0.1 mph and 0.01 mile.
        var kmPerUnit = ConsoleUnits.KmPer(consoleUnit);
        return new PadFrame(
            status,
            U16(data, 3) * 0.1 * kmPerUnit,
            U16(data, 5),
            U16(data, 7) * 10 * kmPerUnit,
            U16(data, 9) * 0.1,
            U16(data, 11));
    }

    static int U16(ReadOnlySpan<byte> b, int at) => b[at] | b[at + 1] << 8;
}

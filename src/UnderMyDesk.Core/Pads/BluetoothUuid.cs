namespace UnderMyDesk.Core.Pads;

public static class BluetoothUuid
{
    const string BaseSuffix = "-0000-1000-8000-00805f9b34fb";

    /// <summary>A 16-bit id such as 0x180A on the Bluetooth base UUID.</summary>
    public static Guid FromShortId(ushort id) => new($"0000{id:x4}{BaseSuffix}");

    /// <summary>"180A" for a 16-bit id on the base UUID, else the full UUID. For log lines.</summary>
    public static string Describe(Guid uuid)
    {
        var text = uuid.ToString();
        return text.StartsWith("0000", StringComparison.Ordinal) && text.EndsWith(BaseSuffix, StringComparison.Ordinal)
            ? text.Substring(4, 4).ToUpperInvariant()
            : text;
    }

    /// <summary>Fitness Machine Service.</summary>
    public static readonly Guid Ftms = FromShortId(0x1826);
}

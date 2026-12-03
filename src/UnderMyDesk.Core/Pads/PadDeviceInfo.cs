using System.Text;

namespace UnderMyDesk.Core.Pads;

/// <summary>The Device Information service (0x180A) of a pad. A field is null when the pad does not give it.</summary>
public sealed record PadDeviceInfo(string? Manufacturer, string? Model, string? Firmware)
{
    public static readonly PadDeviceInfo Empty = new(null, null, null);

    public static readonly Guid Service = BluetoothUuid.FromShortId(0x180A);
    public static readonly Guid ManufacturerName = BluetoothUuid.FromShortId(0x2A29);
    public static readonly Guid ModelNumber = BluetoothUuid.FromShortId(0x2A24);
    public static readonly Guid FirmwareRevision = BluetoothUuid.FromShortId(0x2A26);

    /// <summary>Reads a UTF-8 string characteristic. Trailing NULs and blanks are dropped; nothing left gives null.</summary>
    public static string? ReadString(ReadOnlySpan<byte> value)
    {
        var text = Encoding.UTF8.GetString(value).TrimEnd('\0').Trim();
        return text.Length > 0 ? text : null;
    }
}

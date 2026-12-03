using System.Globalization;

namespace UnderMyDesk.Core.Pads;

/// <summary>A pad model with its product name and the protocol it speaks.</summary>
public sealed record KnownPad(string Model, string Brand, string Product, string ProtocolId)
{
    public string Name => $"{Brand} {Product}";
}

/// <summary>Pad models by model number, and the names the app shows for a pad.</summary>
public static class KnownPads
{
    public const string FallbackName = "Walking pad";

    static readonly KnownPad[] Table =
    [
        new("URTM028", "UREVO", "SpaceWalk E3S", "fff0"),
    ];

    public static IReadOnlyList<KnownPad> All => Table;

    /// <summary>Looks up a model number from 0x180A, or an advertised name. Ignores case.</summary>
    public static KnownPad? Find(string? model) =>
        Clean(model) is { } key
            ? Table.FirstOrDefault(p => string.Equals(p.Model, key, StringComparison.OrdinalIgnoreCase))
            : null;

    /// <summary>
    /// The custom name, else the product name of a known model ("UREVO SpaceWalk E3S"), else manufacturer and model
    /// from 0x180A, else the model or advertised name, else "Walking pad".
    /// </summary>
    public static string DisplayName(string? customName, string? manufacturer, string? model, string? localName)
    {
        if (Clean(customName) is { } custom)
            return custom;
        if ((Find(model) ?? Find(localName)) is { } known)
            return known.Name;
        if (Clean(manufacturer) is { } maker && Clean(model) is { } number)
            return $"{maker} {number}";
        return Clean(model) ?? Clean(localName) ?? FallbackName;
    }

    /// <summary>"URTM028 · 54:50:00:27:44:06": the model, else the advertised name, then the address.</summary>
    public static string Details(ulong address, string? model, string? localName) =>
        (Clean(model) ?? Clean(localName)) is { } name
            ? $"{name} · {FormatAddress(address)}"
            : FormatAddress(address);

    /// <summary>"54:50:00:27:44:06"</summary>
    public static string FormatAddress(ulong address)
    {
        var hex = (address & 0xFFFF_FFFF_FFFF).ToString("X12", CultureInfo.InvariantCulture);
        return string.Join(':', Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
    }

    static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

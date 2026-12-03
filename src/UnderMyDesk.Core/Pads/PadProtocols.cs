using UnderMyDesk.Core.Pads.Protocols;

namespace UnderMyDesk.Core.Pads;

/// <summary>Every protocol the app speaks. The order is the preference when a pad offers more than one.</summary>
public static class PadProtocols
{
    public static IReadOnlyList<IPadProtocol> All { get; } = [Fff0Protocol.Instance];

    public static IPadProtocol? ById(string? id) =>
        id is null ? null : All.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the scanner should list the device.</summary>
    public static bool IsPad(PadAdvertisement ad) =>
        KnownPads.Find(ad.LocalName) is not null || All.Any(p => p.IsAdvertisedBy(ad));

    /// <summary>
    /// The protocol to try first on connect: the saved one, else the one of a known model. Null means the pad's
    /// services decide.
    /// </summary>
    public static IPadProtocol? Preferred(string? savedId, string? model, string? localName) =>
        ById(savedId) ?? ById(KnownPads.Find(model)?.ProtocolId) ?? ById(KnownPads.Find(localName)?.ProtocolId);

    /// <summary>The first protocol, in <see cref="All"/> order, whose service is among <paramref name="services"/>.</summary>
    public static IPadProtocol? ForServices(IEnumerable<Guid> services)
    {
        var offered = services.ToHashSet();
        return All.FirstOrDefault(p => offered.Contains(p.Service));
    }
}

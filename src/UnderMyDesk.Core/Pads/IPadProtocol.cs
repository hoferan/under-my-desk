namespace UnderMyDesk.Core.Pads;

/// <summary>
/// What one family of pads speaks over GATT: which service and characteristics, which bytes to write first, and how
/// to read a status frame. Implementations are stateless singletons listed in <see cref="PadProtocols.All"/>.
/// </summary>
public interface IPadProtocol
{
    /// <summary>Stored in the settings, so it must not change once released. Lower case, such as "fff0".</summary>
    string Id { get; }

    /// <summary>Looked for on the pad when it connects.</summary>
    Guid Service { get; }

    Guid Notify { get; }

    /// <summary>Where <see cref="Handshake"/> goes. Null when the protocol needs no handshake.</summary>
    Guid? Write { get; }

    /// <summary>Written in this order, with response, after subscribing. Every call returns fresh copies.</summary>
    IReadOnlyList<byte[]> Handshake { get; }

    /// <summary>Decides whether the scanner lists the device. The protocol itself is picked on connect.</summary>
    bool IsAdvertisedBy(PadAdvertisement ad);

    /// <summary>Returns null for anything that is not a status frame. Never throws.</summary>
    PadFrame? Decode(ReadOnlySpan<byte> data);
}

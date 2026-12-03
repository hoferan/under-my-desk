namespace UnderMyDesk.Core.Pads;

/// <summary>What a scan saw of one device. <see cref="LocalName"/> is empty when the device sent none.</summary>
public sealed record PadAdvertisement(ulong Address, string LocalName, IReadOnlyCollection<Guid> ServiceUuids, short Rssi);

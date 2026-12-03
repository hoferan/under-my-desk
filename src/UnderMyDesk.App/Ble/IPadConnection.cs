using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Pads;

namespace UnderMyDesk.App.Ble;

/// <summary>What <see cref="Services.PadService"/> needs from <see cref="PadConnection"/>, so tests can fake it.</summary>
internal interface IPadConnection : IAsyncDisposable
{
    event Action<ulong, PadFrame>? FrameReceived;
    event Action<ulong?>? ConnectionChanged;
    event Action<ulong, IPadProtocol, PadDeviceInfo>? Identified;
    event Action<ulong>? Unsupported;
    ulong? ActiveAddress { get; }
    void SetPads(IReadOnlyCollection<PadEntry> pads);
    Task RunAsync(CancellationToken ct);
}

using System.Collections.Concurrent;
using System.Runtime.InteropServices.WindowsRuntime;
using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Units;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;

namespace UnderMyDesk.App.Ble;

/// <summary>
/// Keeps a GATT session with one of the known pads: waits until any of them advertises (the first one seen wins),
/// connects, picks the protocol, reads the device information, subscribes, handshakes, streams frames and
/// reconnects. Which bytes go where comes from the <see cref="IPadProtocol"/>; this class only does the WinRT side.
/// Events are raised on background threads; marshal to the UI thread before touching UI objects.
/// </summary>
public sealed class PadConnection : IPadConnection
{
    static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(5);
    // Short pause after a normal disconnect, so a pad that drops right after each handshake can't cause a tight loop.
    static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(2);
    // A pad without a known protocol stays that way, so it is ignored for a while instead of woken every few seconds.
    static readonly TimeSpan UnsupportedDelay = TimeSpan.FromMinutes(1);
    static readonly TimeSpan HandshakeGap = TimeSpan.FromMilliseconds(200);
    static readonly TimeSpan RepeatLogInterval = TimeSpan.FromMinutes(1);

    readonly CancellationTokenSource _stop = new();
    // The retry loop runs every few seconds while the pad is unreachable; identical lines are logged once a minute.
    readonly LogThrottle _retryLog = new(RepeatLogInterval, () => DateTime.UtcNow, Log.Write);
    // Idle pads repeat the same notification every second.
    readonly LogThrottle _notifyLog = new(RepeatLogInterval, () => DateTime.UtcNow, Log.Write);
    // Unsupported pads and when to try them again. Read by the watcher callback, written by the loop.
    readonly ConcurrentDictionary<ulong, DateTime> _ignoredUntil = new();
    // Guards _pads against _activeAddress, so a pad removed from the list is never claimed afterwards.
    readonly object _gate = new();
    volatile IReadOnlyDictionary<ulong, PadEntry> _pads;
    ulong? _activeAddress;
    Task? _loop;
    int _disposed;

    BluetoothLEDevice? _device;
    GattDeviceService? _service;
    GattSession? _session;
    GattCharacteristic? _notify;
    GattCharacteristic? _write;
    // Written before _protocol, whose volatile write publishes it to the notification thread.
    ulong _address;
    volatile IPadProtocol? _protocol;
    // Frames are forwarded only once the handshake is done and ConnectionChanged has been raised.
    volatile bool _forwardFrames;
    volatile TaskCompletionSource? _disconnected;

    /// <param name="pads">The pads to wait for. Each one's saved protocol is tried first on connect; without one, or
    /// when the pad lacks its service, the pad's services pick a protocol from <see cref="PadProtocols.All"/>.</param>
    public PadConnection(IReadOnlyCollection<PadEntry> pads) => _pads = ToMap(pads);

    /// <summary>Raised for each status frame, with the address of the pad that sent it and the unit it was read in.</summary>
    public event Action<ulong, PadFrame, DistanceUnit>? FrameReceived;

    /// <summary>The address of the pad that just connected, or null when it disconnected.</summary>
    public event Action<ulong?>? ConnectionChanged;

    /// <summary>Raised once per connect, before the handshake, with the protocol in use and the 0x180A values.</summary>
    public event Action<ulong, IPadProtocol, PadDeviceInfo>? Identified;

    /// <summary>Raised when the pad has none of the services in <see cref="PadProtocols.All"/>.</summary>
    public event Action<ulong>? Unsupported;

    /// <summary>The pad being connected or connected now, or null while waiting.</summary>
    public ulong? ActiveAddress
    {
        get
        {
            lock (_gate)
                return _activeAddress;
        }
    }

    /// <summary>
    /// Replaces the pads to wait for. A wait in progress picks the change up at once; a pad connected now stays
    /// connected, and so does one being connected (see <see cref="ActiveAddress"/>).
    /// </summary>
    public void SetPads(IReadOnlyCollection<PadEntry> pads)
    {
        var map = ToMap(pads);
        lock (_gate)
            _pads = map;
    }

    bool TryClaim(ulong address)
    {
        lock (_gate)
        {
            if (!_pads.ContainsKey(address))
                return false;
            _activeAddress = address;
            return true;
        }
    }

    static IReadOnlyDictionary<ulong, PadEntry> ToMap(IReadOnlyCollection<PadEntry> pads) =>
        pads.GroupBy(p => p.Address).ToDictionary(g => g.Key, g => g.First());

    /// <summary>Runs until <paramref name="ct"/> is cancelled or the connection is disposed. Never faults.</summary>
    public Task RunAsync(CancellationToken ct)
    {
        if (_loop is not null)
            throw new InvalidOperationException("RunAsync was already called.");
        var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _stop.Token);
        // Task.Run keeps the loop off the caller's synchronization context, so its awaits never need the UI thread.
        _loop = Task.Run(async () =>
        {
            using (linked)
                await LoopAsync(linked.Token).ConfigureAwait(false);
        });
        return _loop;
    }

    async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TimeSpan delay;
            try
            {
                delay = await ConnectOnceAsync(ct);
            }
            catch (Exception ex)
            {
                // Last resort, so nothing can end the loop except cancellation.
                _retryLog.Write($"connection loop error: {ex}");
                delay = RetryDelay;
            }
            await DelayAsync(delay, ct);
        }
    }

    /// <summary>One pass from watching to disconnect. Returns how long to wait before the next pass.</summary>
    async Task<TimeSpan> ConnectOnceAsync(CancellationToken ct)
    {
        var connected = false;
        try
        {
            var address = await WaitForAdvertisementAsync(ct);
            if (!TryClaim(address))
                return TimeSpan.Zero;
            var preferred = _pads.TryGetValue(address, out var entry) ? entry.PreferredProtocol : null;
            await ConnectAsync(address, ct);
            if (await ResolveProtocolAsync(preferred, ct) is not { } protocol)
            {
                _ignoredUntil[address] = DateTime.UtcNow + UnsupportedDelay;
                Raise(() => Unsupported?.Invoke(address));
                return ReconnectDelay;
            }
            await KeepConnectedAsync(ct);
            var info = await ReadDeviceInfoAsync(ct);
            _retryLog.Write($"identified {KnownPads.FormatAddress(address)}: protocol {protocol.Id}, " +
                $"'{info.Manufacturer}' '{info.Model}' firmware '{info.Firmware}'");
            Raise(() => Identified?.Invoke(address, protocol, info));
            _address = address;
            await SubscribeAsync(protocol, ct);
            await HandshakeAsync(protocol, ct);
            connected = true;
            _retryLog.Reset();
            Log.Write($"connected to {KnownPads.FormatAddress(address)}");
            Raise(() => ConnectionChanged?.Invoke(address));
            _forwardFrames = true;
            await WaitForDisconnectAsync(ct);
            return ReconnectDelay;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return ReconnectDelay;
        }
        catch (Exception ex)
        {
            // Any GATT call can throw (the probe crashed subscribing to 0x2A05), so every failure lands here.
            _retryLog.Write($"connection error: {ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message}");
            return RetryDelay;
        }
        finally
        {
            Cleanup();
            if (connected)
            {
                Log.Write("disconnected");
                Raise(() => ConnectionChanged?.Invoke(null));
            }
        }
    }

    // Connecting to an address that isn't advertising can wake a sleeping pad, so only connect after seeing it.
    // Passive scanning is enough to match the address; only the picker needs the names from scan responses.
    async Task<ulong> WaitForAdvertisementAsync(CancellationToken ct)
    {
        var seen = new TaskCompletionSource<ulong>(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Passive };
        watcher.Received += (_, e) =>
        {
            if (_pads.ContainsKey(e.BluetoothAddress) && !IsIgnored(e.BluetoothAddress))
                seen.TrySetResult(e.BluetoothAddress);
        };
        watcher.Stopped += (_, e) =>
        {
            if (e.Error != BluetoothError.Success)
                seen.TrySetException(new InvalidOperationException($"advertisement watcher stopped: {e.Error}"));
        };
        _retryLog.Write($"watching for {string.Join(", ", _pads.Keys.Select(KnownPads.FormatAddress))}");
        ulong address;
        try
        {
            watcher.Start();
            address = await seen.Task.WaitAsync(ct);
        }
        finally
        {
            watcher.Stop();
        }
        _retryLog.Write($"seen {KnownPads.FormatAddress(address)}");
        return address;
    }

    bool IsIgnored(ulong address)
    {
        if (!_ignoredUntil.TryGetValue(address, out var until))
            return false;
        if (DateTime.UtcNow < until)
            return true;
        _ignoredUntil.TryRemove(address, out _);
        return false;
    }

    async Task ConnectAsync(ulong address, CancellationToken ct)
    {
        _retryLog.Write("connecting");
        _device = await BluetoothLEDevice.FromBluetoothAddressAsync(address).AsTask(ct)
            ?? throw new InvalidOperationException("device not available");
        _device.ConnectionStatusChanged += OnConnectionStatusChanged;
    }

    async Task KeepConnectedAsync(CancellationToken ct)
    {
        _session = await GattSession.FromDeviceIdAsync(_device!.BluetoothDeviceId).AsTask(ct);
        _session.MaintainConnection = true;
    }

    /// <summary>Opens the protocol's service and returns the protocol, or returns null when no protocol fits.</summary>
    async Task<IPadProtocol?> ResolveProtocolAsync(IPadProtocol? preferred, CancellationToken ct)
    {
        if (preferred is not null)
        {
            var result = await _device!.GetGattServicesForUuidAsync(preferred.Service, BluetoothCacheMode.Uncached).AsTask(ct);
            if (result.Status != GattCommunicationStatus.Success)
                throw new InvalidOperationException($"{preferred.Id} service lookup failed ({result.Status})");
            if (result.Services.Count > 0)
            {
                _service = result.Services[0];
                DisposeAll(result.Services.Skip(1));
                return preferred;
            }
            _retryLog.Write($"no {preferred.Id} service, looking at all services");
        }

        var all = await _device!.GetGattServicesAsync(BluetoothCacheMode.Uncached).AsTask(ct);
        if (all.Status != GattCommunicationStatus.Success)
            throw new InvalidOperationException($"service discovery failed ({all.Status})");
        var protocol = PadProtocols.ForServices(all.Services.Select(s => s.Uuid));
        _service = protocol is null ? null : all.Services.First(s => s.Uuid == protocol.Service);
        DisposeAll(all.Services.Where(s => !ReferenceEquals(s, _service)));
        if (protocol is null)
            _retryLog.Write("unsupported pad, no known protocol among its services: "
                + string.Join(", ", all.Services.Select(s => BluetoothUuid.Describe(s.Uuid))));
        else
            _retryLog.Write($"pad offers protocol {protocol.Id}");
        return protocol;
    }

    // Read-only and best effort: a pad without 0x180A, or a failed read, only leaves fields null.
    async Task<PadDeviceInfo> ReadDeviceInfoAsync(CancellationToken ct)
    {
        GattDeviceService? service = null;
        try
        {
            var result = await _device!.GetGattServicesForUuidAsync(PadDeviceInfo.Service, BluetoothCacheMode.Uncached).AsTask(ct);
            if (result.Status != GattCommunicationStatus.Success || result.Services.Count == 0)
            {
                _retryLog.Write($"no device information ({result.Status})");
                return PadDeviceInfo.Empty;
            }
            service = result.Services[0];
            DisposeAll(result.Services.Skip(1));
            return new PadDeviceInfo(
                await ReadStringAsync(service, PadDeviceInfo.ManufacturerName, ct),
                await ReadStringAsync(service, PadDeviceInfo.ModelNumber, ct),
                await ReadStringAsync(service, PadDeviceInfo.FirmwareRevision, ct));
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _retryLog.Write($"reading device information failed: {ex.Message}");
            return PadDeviceInfo.Empty;
        }
        finally
        {
            if (service is not null)
                Try(service.Dispose, "dispose device information service");
        }
    }

    async Task<string?> ReadStringAsync(GattDeviceService service, Guid uuid, CancellationToken ct)
    {
        try
        {
            var found = await service.GetCharacteristicsForUuidAsync(uuid, BluetoothCacheMode.Uncached).AsTask(ct);
            if (found.Status != GattCommunicationStatus.Success || found.Characteristics.Count == 0)
                return null;
            var read = await found.Characteristics[0].ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(ct);
            return read.Status == GattCommunicationStatus.Success ? PadDeviceInfo.ReadString(read.Value.ToArray()) : null;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _retryLog.Write($"reading {BluetoothUuid.Describe(uuid)} failed: {ex.Message}");
            return null;
        }
    }

    async Task SubscribeAsync(IPadProtocol protocol, CancellationToken ct)
    {
        _notify = await GetCharacteristicAsync(protocol.Notify, ct);
        _write = protocol.Write is { } write ? await GetCharacteristicAsync(write, ct) : null;
        _protocol = protocol;
        _notify.ValueChanged += OnValueChanged;
        var status = await _notify.WriteClientCharacteristicConfigurationDescriptorAsync(
            GattClientCharacteristicConfigurationDescriptorValue.Notify).AsTask(ct);
        if (status != GattCommunicationStatus.Success)
            throw new InvalidOperationException($"subscribing to {BluetoothUuid.Describe(protocol.Notify)} failed ({status})");
        _retryLog.Write($"subscribed to {BluetoothUuid.Describe(protocol.Notify)}");
    }

    async Task<GattCharacteristic> GetCharacteristicAsync(Guid uuid, CancellationToken ct)
    {
        var result = await _service!.GetCharacteristicsForUuidAsync(uuid, BluetoothCacheMode.Uncached).AsTask(ct);
        if (result.Status != GattCommunicationStatus.Success || result.Characteristics.Count == 0)
            throw new InvalidOperationException($"characteristic {BluetoothUuid.Describe(uuid)} not found ({result.Status})");
        return result.Characteristics[0];
    }

    // The handshake frames are the only writes this app ever sends to the pad.
    async Task HandshakeAsync(IPadProtocol protocol, CancellationToken ct)
    {
        if (_write is null)
            return;
        foreach (var frame in protocol.Handshake)
        {
            var result = await _write.WriteValueWithResultAsync(frame.AsBuffer(), GattWriteOption.WriteWithResponse).AsTask(ct);
            _retryLog.Write($"handshake {Convert.ToHexString(frame)}: {result.Status}");
            if (result.Status != GattCommunicationStatus.Success)
                throw new InvalidOperationException($"handshake failed ({result.Status}, protocol error {result.ProtocolError})");
            await Task.Delay(HandshakeGap, ct);
        }
    }

    async Task WaitForDisconnectAsync(CancellationToken ct)
    {
        // Fresh completion source first, then check the status, so a drop in between is never missed.
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _disconnected = disconnected;
        if (_device!.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
            return;
        await disconnected.Task.WaitAsync(ct);
    }

    // WinRT objects can throw even on unhook or dispose once the link is gone, so each call is guarded.
    void Cleanup()
    {
        var notify = _notify;
        var device = _device;
        if (notify is not null)
            Try(() => notify.ValueChanged -= OnValueChanged, "unhook notifications");
        if (device is not null)
            Try(() => device.ConnectionStatusChanged -= OnConnectionStatusChanged, "unhook connection status");
        if (_service is { } service)
            Try(service.Dispose, "dispose service");
        if (_session is { } session)
            Try(session.Dispose, "dispose session");
        if (device is not null)
            Try(device.Dispose, "dispose device");
        _forwardFrames = false;
        lock (_gate)
            _activeAddress = null;
        _notify = null;
        _write = null;
        _protocol = null;
        _service = null;
        _session = null;
        _device = null;
        _disconnected = null;
    }

    void OnConnectionStatusChanged(BluetoothLEDevice sender, object args)
    {
        Log.Write($"connection status: {sender.ConnectionStatus}");
        if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
            _disconnected?.TrySetResult();
    }

    void OnValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args)
    {
        if (_protocol is not { } protocol)
            return;
        var data = args.CharacteristicValue.ToArray();
        // Raw bytes before decoding, so frames of a pad the decoder doesn't understand can still be captured.
        if (Log.LogFrames)
            _notifyLog.Write($"notify {protocol.Id} {Convert.ToHexString(data)}");
        // A pad that never finishes connecting must not move the tracker or leave a live speed behind.
        if (!_forwardFrames)
            return;
        var address = _address;
        // Looked up for every frame, so a unit changed in Settings applies to the walk in progress.
        var unit = _pads.TryGetValue(address, out var entry) ? entry.EffectiveConsoleUnit : PadEntry.RegionConsoleUnit;
        if (protocol.Decode(data, unit) is { } frame)
            Raise(() => FrameReceived?.Invoke(address, frame, unit));
    }

    static void DisposeAll(IEnumerable<GattDeviceService> services)
    {
        foreach (var service in services)
            Try(service.Dispose, "dispose service");
    }

    static void Raise(Action raise)
    {
        try
        {
            raise();
        }
        catch (Exception ex)
        {
            Log.Write($"event handler failed: {ex}");
        }
    }

    static void Try(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Log.Write($"{what} failed: {ex.Message}");
        }
    }

    static async Task DelayAsync(TimeSpan delay, CancellationToken ct)
    {
        try
        {
            await Task.Delay(delay, ct);
        }
        catch (OperationCanceledException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        _stop.Cancel();
        // ConfigureAwait(false): callers may block the UI thread on this (App.OnExit).
        if (_loop is not null)
            await _loop.ConfigureAwait(false);
        _stop.Dispose();
    }
}

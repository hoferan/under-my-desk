using UnderMyDesk.Core.Pads;
using Windows.Devices.Bluetooth;
using Windows.Devices.Radios;

namespace UnderMyDesk.App.Ble;

/// <summary>What <see cref="Services.PadService"/> needs from <see cref="BluetoothWatch"/>, so tests can fake it.</summary>
internal interface IBluetoothWatch : IDisposable
{
    /// <summary>Raised on a background thread after each check and whenever the radio is switched on or off.</summary>
    event Action<BluetoothState>? Changed;

    /// <summary>Checks the adapter and its radio in the background, then follows the radio.</summary>
    void Check();
}

/// <summary>Follows whether the PC has a Bluetooth LE adapter and whether its radio is on. It never switches the radio.</summary>
public sealed class BluetoothWatch : IBluetoothWatch
{
    readonly object _gate = new();
    Radio? _radio;
    bool _disposed;

    public event Action<BluetoothState>? Changed;

    public void Check() => _ = CheckAndFollowAsync();

    async Task CheckAndFollowAsync()
    {
        var (state, radio) = await ReadAsync().ConfigureAwait(false);
        lock (_gate)
        {
            if (_disposed)
                return;
            Follow(radio);
        }
        Raise(state);
    }

    // Called under _gate.
    void Follow(Radio? radio)
    {
        if (_radio is { } old)
            Try(() => old.StateChanged -= OnRadioChanged);
        _radio = radio;
        if (radio is not null)
            Try(() => radio.StateChanged += OnRadioChanged);
    }

    void OnRadioChanged(Radio sender, object args) => Raise(Map(sender.State));

    void Raise(BluetoothState state)
    {
        try
        {
            Changed?.Invoke(state);
        }
        catch (Exception ex)
        {
            Log.Write($"Bluetooth state handler failed: {ex}");
        }
    }

    /// <summary>Checks once, without following the radio.</summary>
    public static async Task<BluetoothState> CheckAsync() => (await ReadAsync().ConfigureAwait(false)).State;

    static async Task<(BluetoothState State, Radio? Radio)> ReadAsync()
    {
        try
        {
            var adapter = await BluetoothAdapter.GetDefaultAsync().AsTask().ConfigureAwait(false);
            if (adapter is null || !adapter.IsLowEnergySupported)
                return (BluetoothState.Unavailable, null);
            var radio = await adapter.GetRadioAsync().AsTask().ConfigureAwait(false);
            return radio is null ? (BluetoothState.Unavailable, null) : (Map(radio.State), radio);
        }
        catch (Exception ex)
        {
            Log.Write($"checking Bluetooth failed: {ex.GetType().Name} 0x{ex.HResult:X8}: {ex.Message}");
            return (BluetoothState.Unknown, null);
        }
    }

    static BluetoothState Map(RadioState state) => state switch
    {
        RadioState.On => BluetoothState.On,
        RadioState.Off or RadioState.Disabled => BluetoothState.Off,
        _ => BluetoothState.Unknown,
    };

    static void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Log.Write($"following the Bluetooth radio failed: {ex.Message}");
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            Follow(null);
        }
    }
}

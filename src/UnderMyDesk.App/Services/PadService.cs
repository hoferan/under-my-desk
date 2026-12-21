using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using UnderMyDesk.App.Ble;
using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.App.Services;

/// <summary>
/// The known pads and the connection to whichever of them is awake. Owns the pad list in the settings: every change
/// to it goes through <see cref="AddPad"/>, <see cref="RenamePad"/>, <see cref="SetConsoleUnit"/>,
/// <see cref="RemovePad"/> or an identified pad.
/// Create it on the UI thread; its events and property changes are raised there.
/// </summary>
public sealed class PadService : ObservableObject, IAsyncDisposable
{
    readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    readonly AppSettings _settings;
    readonly Func<bool> _save;
    readonly Func<IReadOnlyCollection<PadEntry>, IPadConnection> _connect;
    readonly IBluetoothWatch? _bluetoothWatch;
    IPadConnection? _connection;
    BluetoothState _bluetooth;
    bool _started;
    bool _stopped;
    ulong? _connectedAddress;
    ulong? _unsupportedAddress;

    /// <summary>Saves the settings file after each change.</summary>
    public PadService(AppSettings settings)
        : this(settings, () => SettingsStore.TrySave(settings), bluetooth: new BluetoothWatch())
    {
    }

    /// <summary>
    /// Tests pass their own <paramref name="save"/> and, to start it without Bluetooth, <paramref name="connect"/>.
    /// Without <paramref name="bluetooth"/> the Bluetooth state stays Unknown.
    /// </summary>
    internal PadService(AppSettings settings, Func<bool> save,
        Func<IReadOnlyCollection<PadEntry>, IPadConnection>? connect = null, IBluetoothWatch? bluetooth = null)
    {
        _settings = settings;
        _save = save;
        _connect = connect ?? (pads => new PadConnection(pads));
        _bluetoothWatch = bluetooth;
        if (bluetooth is not null)
            bluetooth.Changed += state => _dispatcher.BeginInvoke(() =>
            {
                if (!_stopped)
                    OnBluetoothChanged(state);
            });
    }

    /// <summary>A status frame from the connected pad, with its address. Raised on the UI thread.</summary>
    public event Action<ulong, PadFrame>? FrameReceived;

    /// <summary>
    /// The pad's speed and distance are read in another unit from now on: address, old unit, new unit. Raised on the UI
    /// thread before any frame read in the new unit.
    /// </summary>
    public event Action<ulong, DistanceUnit, DistanceUnit>? ConsoleUnitChanged;

    public IReadOnlyList<PadEntry> Pads => _settings.Pads;

    /// <summary>The pad connected now, or null.</summary>
    public PadEntry? ConnectedPad => _connectedAddress is { } address ? Find(address) : null;

    public bool Connected => ConnectedPad is not null;

    /// <summary>A pad that connected but speaks none of the known protocols, until a pad connects normally.</summary>
    public PadEntry? UnsupportedPad => _unsupportedAddress is { } address ? Find(address) : null;

    /// <summary>
    /// The connected pad's name, else the name of the only pad. Empty when several pads are known and none is
    /// connected, or when there is no pad.
    /// </summary>
    public string DisplayName => (ConnectedPad ?? (Pads.Count == 1 ? Pads[0] : null))?.DisplayName ?? "";

    /// <summary>Whether Bluetooth LE is there and on. Unknown until the first check is done.</summary>
    public BluetoothState Bluetooth => _bluetooth;

    public PadEntry? Find(ulong address) => Pads.FirstOrDefault(p => p.Address == address);

    /// <summary>Starts following the Bluetooth radio and waiting for the known pads.</summary>
    public void Start()
    {
        _started = true;
        _bluetoothWatch?.Check();
        Reconnect();
    }

    /// <summary>
    /// Drops the connection and starts waiting for the pads again, with a new advertisement watcher, and checks
    /// Bluetooth again. Does nothing before <see cref="Start"/>.
    /// </summary>
    public void Restart()
    {
        if (!_started || _stopped)
            return;
        Log.Write("restarting the pad connection");
        _bluetoothWatch?.Check();
        Reconnect();
    }

    internal void OnBluetoothChanged(BluetoothState state)
    {
        if (_bluetooth == state)
            return;
        Log.Write($"Bluetooth: {state}");
        _bluetooth = state;
        OnPropertyChanged(nameof(Bluetooth));
    }

    /// <summary>
    /// Adds the scanned pad, saves and starts waiting for it as well. A pad already in the list stays as it is.
    /// Returns false when the settings could not be saved; the pad is then not added, so the caller can try again.
    /// </summary>
    public bool AddPad(PadAdvertisement ad)
    {
        if (Find(ad.Address) is not null)
            return true;
        var entry = new PadEntry(ad.Address) { LocalName = ad.LocalName.Length > 0 ? ad.LocalName : null };
        if (!Insert(entry, Pads.Count))
            return false;
        Log.Write($"pad added: {KnownPads.FormatAddress(ad.Address)} '{ad.LocalName}'");
        return true;
    }

    /// <summary>
    /// Puts a removed pad back at <paramref name="index"/> with everything it had, and waits for it again. Does
    /// nothing when the pad is in the list.
    /// </summary>
    public void RestorePad(PadEntry entry, int index)
    {
        if (Find(entry.Address) is not null)
            return;
        Log.Write($"pad restored: {KnownPads.FormatAddress(entry.Address)}");
        Insert(entry, Math.Clamp(index, 0, Pads.Count));
    }

    bool Insert(PadEntry entry, int index)
    {
        var before = Pads;
        _settings.Pads = [.. before.Take(index), entry, .. before.Skip(index)];
        if (!_save())
        {
            _settings.Pads = before;
            return false;
        }
        RaisePadsChanged();
        if (_connection is null)
            Reconnect();
        else
            _connection.SetPads(Pads);
        return true;
    }

    /// <summary>Sets the pad's custom name. Null or blank goes back to the automatic name.</summary>
    public void RenamePad(ulong address, string? name)
    {
        var custom = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        if (Find(address) is not { } entry || entry.CustomName == custom)
            return;
        Replace(entry with { CustomName = custom });
    }

    /// <summary>
    /// Saves what the pad's console is set to. Frames from then on are read in that unit, also while the pad is
    /// connected, and <see cref="ConsoleUnitChanged"/> lets the tracker correct the pad's walks. Does nothing for a pad
    /// whose protocol has fixed units.
    /// </summary>
    public void SetConsoleUnit(ulong address, DistanceUnit unit)
    {
        if (Find(address) is not { } entry || entry.ConsoleUnit == unit
            || entry.PreferredProtocol is { UsesConsoleUnit: false })
            return;
        var before = entry.EffectiveConsoleUnit;
        Log.Write($"pad {KnownPads.FormatAddress(address)}: console shows {unit}");
        Replace(entry with { ConsoleUnit = unit });
        if (before == unit)
            return;
        try
        {
            ConsoleUnitChanged?.Invoke(address, before, unit);
        }
        catch (Exception ex)
        {
            Log.Write($"ConsoleUnitChanged handler failed: {ex}");
        }
    }

    /// <summary>Removes the pad and saves. Removing the connected pad disconnects it.</summary>
    public void RemovePad(ulong address)
    {
        if (Find(address) is null)
            return;
        Log.Write($"pad removed: {KnownPads.FormatAddress(address)}");
        if (_unsupportedAddress == address)
            _unsupportedAddress = null;
        SetPads(Pads.Where(p => p.Address != address).ToArray());
        // Connected or connecting to another pad: keep that link, just stop waiting for this one.
        if (_connection is not null && Pads.Count > 0 && _connectedAddress != address)
        {
            _connection.SetPads(Pads);
            if (_connection.ActiveAddress != address)
                return;
        }
        Reconnect();
    }

    void Replace(PadEntry entry)
    {
        SetPads(Pads.Select(p => p.Address == entry.Address ? entry : p).ToArray());
        _connection?.SetPads(Pads);
    }

    void SetPads(IReadOnlyList<PadEntry> pads)
    {
        _settings.Pads = pads;
        _save();
        RaisePadsChanged();
    }

    void RaisePadsChanged()
    {
        OnPropertyChanged(nameof(Pads));
        OnPropertyChanged(nameof(ConnectedPad));
        OnPropertyChanged(nameof(UnsupportedPad));
        OnPropertyChanged(nameof(DisplayName));
    }

    // Replaces the connection. The old one is disposed in the background, so the UI thread does not wait for the
    // BLE disconnect.
    void Reconnect()
    {
        if (_stopped)
            return;
        var old = _connection;
        _connection = null;
        if (old is not null)
        {
            _ = old.DisposeAsync().AsTask().ContinueWith(
                t => Log.Write($"disposing old pad connection failed: {t.Exception}"),
                TaskContinuationOptions.OnlyOnFaulted);
        }
        if (_connectedAddress is not null)
            OnConnectionChanged(null);
        if (!_started || Pads.Count == 0)
            return;

        var connection = _connect(Pads);
        _connection = connection;
        // Events from a connection that was replaced must not reach the tracker.
        connection.FrameReceived += (address, frame, unit) =>
        {
            Log.Frame(frame);
            Post(connection, () =>
            {
                // Read before the pad's console unit changed, and posted before the tracker corrected its walks.
                if (Find(address) is { } pad && pad.EffectiveConsoleUnit != unit)
                    Log.Write($"dropped a frame read in {unit}");
                else
                    OnFrame(address, frame);
            });
        };
        connection.ConnectionChanged += address => Post(connection, () => OnConnectionChanged(address));
        connection.Identified += (address, protocol, info) => Post(connection, () => OnIdentified(address, protocol, info));
        connection.Unsupported += address => Post(connection, () => OnUnsupported(address));
        _ = connection.RunAsync(CancellationToken.None);
    }

    void Post(IPadConnection connection, Action action) => _dispatcher.BeginInvoke(() =>
    {
        if (ReferenceEquals(connection, _connection) && !_stopped)
            action();
    });

    internal void OnFrame(ulong address, PadFrame frame)
    {
        try
        {
            FrameReceived?.Invoke(address, frame);
        }
        catch (Exception ex)
        {
            Log.Write($"FrameReceived handler failed: {ex}");
        }
    }

    internal void OnConnectionChanged(ulong? address)
    {
        if (_connectedAddress == address)
            return;
        _connectedAddress = address;
        if (address is not null)
            _unsupportedAddress = null;
        OnPropertyChanged(nameof(ConnectedPad));
        OnPropertyChanged(nameof(Connected));
        OnPropertyChanged(nameof(UnsupportedPad));
        OnPropertyChanged(nameof(DisplayName));
    }

    // A value the pad did not give this time keeps the one saved from an earlier connect.
    internal void OnIdentified(ulong address, IPadProtocol protocol, PadDeviceInfo info)
    {
        if (_unsupportedAddress == address)
        {
            _unsupportedAddress = null;
            OnPropertyChanged(nameof(UnsupportedPad));
        }
        if (Find(address) is not { } entry)
            return;
        var updated = entry with
        {
            ProtocolId = protocol.Id,
            Manufacturer = info.Manufacturer ?? entry.Manufacturer,
            Model = info.Model ?? entry.Model,
            Firmware = info.Firmware ?? entry.Firmware,
            // Saved, so a later change of the Windows home location doesn't change how this pad is read.
            ConsoleUnit = entry.ConsoleUnit ?? PadEntry.RegionConsoleUnit,
        };
        if (updated != entry)
            Replace(updated);
    }

    internal void OnUnsupported(ulong address)
    {
        _unsupportedAddress = address;
        OnPropertyChanged(nameof(UnsupportedPad));
    }

    /// <summary>Disconnects. Safe to block on from the UI thread: no event needs it.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_stopped)
            return;
        _stopped = true;
        _bluetoothWatch?.Dispose();
        var connection = _connection;
        _connection = null;
        if (connection is not null)
            await connection.DisposeAsync().ConfigureAwait(false);
    }
}

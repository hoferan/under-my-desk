using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using UnderMyDesk.App.Ble;
using UnderMyDesk.App.Services;
using UnderMyDesk.Core.Pads;

namespace UnderMyDesk.App.ViewModels;

/// <summary>
/// The pad list of the picker and the welcome screen. It scans but never connects, so it names each pad from its
/// advertisement only. Create and use it on the UI thread; <see cref="Dispose"/> stops a scan in progress.
/// </summary>
public sealed partial class PadScanViewModel : ObservableObject, IDisposable
{
    static readonly TimeSpan ScanDuration = TimeSpan.FromSeconds(15);

    readonly PadScanner _scanner = new();
    readonly CancellationTokenSource _closing = new();
    readonly Func<Task<BluetoothState>> _checkBluetooth;
    SignalOrder _order = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    FoundPad? _selected;

    [ObservableProperty] string _status = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBluetoothProblem))]
    string _bluetoothProblem = "";

    [ObservableProperty] bool _canOpenBluetoothSettings;

    public PadScanViewModel() : this(BluetoothWatch.CheckAsync)
    {
    }

    /// <summary>Tests pass their own Bluetooth check.</summary>
    internal PadScanViewModel(Func<Task<BluetoothState>> checkBluetooth) => _checkBluetooth = checkBluetooth;

    public ObservableCollection<FoundPad> Pads { get; } = [];

    public bool HasSelection => Selected is not null;

    /// <summary>True when the last scan couldn't run because of Bluetooth; <see cref="BluetoothProblem"/> says why.</summary>
    public bool HasBluetoothProblem => BluetoothProblem.Length > 0;

    // Started on the UI thread, so each await resumes on the dispatcher and the list can be updated directly. The
    // command stays disabled while a scan runs.
    [RelayCommand]
    async Task ScanAsync()
    {
        Pads.Clear();
        _order = new SignalOrder();
        Selected = null;
        ShowBluetooth(BluetoothState.Unknown);
        Status = "Scanning…";
        try
        {
            if (ShowBluetooth(await _checkBluetooth()))
            {
                Status = "";
                return;
            }
            await foreach (var ad in _scanner.ScanAsync(ScanDuration, _closing.Token))
                Seen(ad, DateTimeOffset.UtcNow);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (BluetoothOffException ex)
        {
            Log.Write(ex.Message);
            // The radio went off, or the adapter went away, after the check above.
            var state = await _checkBluetooth();
            ShowBluetooth(state == BluetoothState.Unavailable ? state : BluetoothState.Off);
            Status = "";
            return;
        }
        catch (Exception ex)
        {
            Log.Write($"scan failed: {ex}");
        }
        Status = Pads.Count == 0 ? "No pad found. Turn it on and scan again." : $"{Pads.Count} found";
    }

    /// <summary>Adds a pad the scan found, or takes its new signal strength, and keeps the strongest on top.</summary>
    internal void Seen(PadAdvertisement ad, DateTimeOffset now)
    {
        if (!Pads.Any(p => p.Address == ad.Address))
            Pads.Add(new FoundPad(ad));
        if (!_order.Update(ad.Address, ad.Rssi, now))
            return;
        // Move keeps the selection, where Clear and Add would lose it.
        for (var i = 0; i < _order.Order.Count; i++)
        {
            var from = IndexOf(_order.Order[i]);
            if (from >= 0 && from != i)
                Pads.Move(from, i);
        }
        foreach (var pad in Pads)
            pad.IsNearest = pad.Address == _order.Nearest;
    }

    int IndexOf(ulong address)
    {
        for (var i = 0; i < Pads.Count; i++)
        {
            if (Pads[i].Address == address)
                return i;
        }
        return -1;
    }

    /// <summary>Shows what keeps Bluetooth from scanning, if anything. Returns true when something does.</summary>
    internal bool ShowBluetooth(BluetoothState state)
    {
        var problem = PadStateText.ScanProblem(state);
        BluetoothProblem = problem ?? "";
        CanOpenBluetoothSettings = state == BluetoothState.Off;
        return problem is not null;
    }

    [RelayCommand]
    void OpenBluetoothSettings() => WindowsSettings.OpenBluetooth();

    public void Dispose() => _closing.Cancel();
}

/// <summary>A pad in the scan list. <see cref="Ad"/> is how it was first seen.</summary>
public sealed partial class FoundPad(PadAdvertisement ad) : ObservableObject
{
    /// <summary>The strongest signal of two or more pads.</summary>
    [ObservableProperty] bool _isNearest;

    public PadAdvertisement Ad { get; } = ad;
    public ulong Address => Ad.Address;
    public string Name => Ad.LocalName;
    public string DisplayName => KnownPads.DisplayName(null, null, null, Ad.LocalName);
    public string Details => KnownPads.Details(Ad.Address, null, Ad.LocalName);
    // Screen readers read this as the list item's name.
    public override string ToString() => IsNearest ? $"{DisplayName}, nearest, {Details}" : $"{DisplayName}, {Details}";
}

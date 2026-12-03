using System.Runtime.CompilerServices;
using System.Threading.Channels;
using UnderMyDesk.Core.Pads;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;

namespace UnderMyDesk.App.Ble;

public sealed class PadScanner
{
    /// <summary>
    /// Yields each device that <see cref="PadProtocols.IsPad"/> accepts when it is first seen, then again with the new
    /// <see cref="PadAdvertisement.Rssi"/> each time its signal strength changes. Ends after <paramref name="duration"/>;
    /// throws OperationCanceledException when <paramref name="ct"/> is cancelled, and
    /// <see cref="BluetoothOffException"/> when Windows stops the scan because the radio is off or not there.
    /// </summary>
    public async IAsyncEnumerable<PadAdvertisement> ScanAsync(TimeSpan duration, [EnumeratorCancellation] CancellationToken ct)
    {
        var found = Channel.CreateUnbounded<PadAdvertisement>();
        var gate = new object();
        // Pads passed on so far, as last passed on.
        var yielded = new Dictionary<ulong, PadAdvertisement>();
        // Pads seen without a name so far. The name often comes only in the scan response, which may carry no
        // services, so the two are merged.
        var unnamed = new Dictionary<ulong, PadAdvertisement>();

        void OnReceived(BluetoothLEAdvertisementWatcher _, BluetoothLEAdvertisementReceivedEventArgs e)
        {
            var ad = new PadAdvertisement(e.BluetoothAddress, e.Advertisement.LocalName ?? "",
                e.Advertisement.ServiceUuids.ToList(), e.RawSignalStrengthInDBm);
            var isNew = true;
            lock (gate)
            {
                if (yielded.TryGetValue(ad.Address, out var known))
                {
                    if (known.Rssi == ad.Rssi)
                        return;
                    // Scan responses and adverts differ in name and services; only the signal is news.
                    ad = known with { Rssi = ad.Rssi };
                    yielded[ad.Address] = ad;
                    isNew = false;
                }
                else if (unnamed.TryGetValue(ad.Address, out var earlier))
                    ad = ad with { ServiceUuids = earlier.ServiceUuids.Union(ad.ServiceUuids).ToList() };
                else if (!PadProtocols.IsPad(ad))
                    return;
                if (isNew)
                {
                    if (ad.LocalName.Length == 0)
                    {
                        unnamed[ad.Address] = ad;
                        return;
                    }
                    unnamed.Remove(ad.Address);
                    yielded[ad.Address] = ad;
                }
            }
            if (isNew)
                Log.Write($"scan found {KnownPads.FormatAddress(ad.Address)} '{ad.LocalName}' {ad.Rssi} dBm");
            found.Writer.TryWrite(ad);
        }

        void OnStopped(BluetoothLEAdvertisementWatcher _, BluetoothLEAdvertisementWatcherStoppedEventArgs e)
        {
            if (e.Error != BluetoothError.Success)
                Log.Write($"scan stopped: {e.Error}");
            found.Writer.TryComplete(e.Error is BluetoothError.RadioNotAvailable or BluetoothError.DisabledByUser
                ? new BluetoothOffException(e.Error)
                : null);
        }

        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
        watcher.Received += OnReceived;
        watcher.Stopped += OnStopped;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(duration);
        try
        {
            Log.Write("scan started");
            watcher.Start();
            while (await WaitToReadAsync(found.Reader, timeout.Token))
            {
                while (found.Reader.TryRead(out var pad))
                    yield return pad;
            }
            ct.ThrowIfCancellationRequested();
        }
        finally
        {
            watcher.Received -= OnReceived;
            watcher.Stopped -= OnStopped;
            watcher.Stop();
        }

        // Pads that never sent a name are still listed, just without one.
        List<PadAdvertisement> leftovers;
        lock (gate)
            leftovers = [.. unnamed.Values];
        foreach (var pad in leftovers)
            yield return pad;
    }

    static async Task<bool> WaitToReadAsync(ChannelReader<PadAdvertisement> reader, CancellationToken timeout)
    {
        try
        {
            return await reader.WaitToReadAsync(timeout);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}

/// <summary>A scan stopped because Bluetooth is off, missing or turned off for apps.</summary>
public sealed class BluetoothOffException(BluetoothError error) : Exception($"scan stopped: {error}")
{
    public BluetoothError Error { get; } = error;
}

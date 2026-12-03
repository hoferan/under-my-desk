using System.Windows;
using FluentAssertions;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.App.Views;
using UnderMyDesk.Core.Pads;

namespace UnderMyDesk.App.SmokeTests;

public class PadScanTests
{
    const ulong Mine = 0x545000274406;
    const ulong Theirs = 0x112233445566;
    static readonly DateTimeOffset T0 = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    static PadAdvertisement Ad(ulong address, short rssi) => new(address, "URTM028", [], rssi);

    [Theory]
    [MemberData(nameof(XamlSmokeTests.Themes), MemberType = typeof(XamlSmokeTests))]
    public void Strongest_pad_comes_first_and_is_marked_nearest(string theme) => UiThread.Run(() =>
    {
        UiThread.UseTheme(theme);
        var picker = new PadPickerWindow { ScanOnLoad = false };
        var scan = picker.Scan;

        scan.Seen(Ad(Theirs, -60), T0);
        scan.Pads.Single().IsNearest.Should().BeFalse("one pad needs no label");

        scan.Seen(Ad(Mine, -75), T0.AddSeconds(0.5));
        scan.Pads.Select(p => p.Address).Should().Equal(Theirs, Mine);
        scan.Pads.Select(p => p.IsNearest).Should().Equal(true, false);
        scan.Selected = scan.Pads[1];

        scan.Seen(Ad(Mine, -71), T0.AddSeconds(3));
        scan.Pads[0].Address.Should().Be(Theirs, "4 dB is within the margin");

        scan.Seen(Ad(Mine, -50), T0.AddSeconds(4));
        scan.Pads.Select(p => p.Address).Should().Equal(Mine, Theirs);
        scan.Pads.Select(p => p.IsNearest).Should().Equal(true, false);
        scan.Selected!.Address.Should().Be(Mine, "moving the row keeps it selected");
        scan.Pads[0].ToString().Should().Contain("nearest");

        UiThread.Layout(picker, 420, 380);
        picker.Close();
    });

    [Theory]
    [InlineData(BluetoothState.Off, "Bluetooth is off. Turn it on to find your pad.", true)]
    [InlineData(BluetoothState.Unavailable, "This PC has no Bluetooth LE.", false)]
    public void Scan_without_bluetooth_says_why_instead_of_no_pad_found(BluetoothState state, string text,
        bool link) => UiThread.Run(() =>
    {
        UiThread.UseTheme("Light");
        var scan = new PadScanViewModel(() => Task.FromResult(state));

        scan.ScanCommand.Execute(null);

        scan.HasBluetoothProblem.Should().BeTrue();
        scan.BluetoothProblem.Should().Be(text);
        scan.CanOpenBluetoothSettings.Should().Be(link);
        scan.Status.Should().BeEmpty();

        var list = new PadListView { DataContext = scan };
        UiThread.Layout(list, 400, 300);
        list.BluetoothBox.Visibility.Should().Be(Visibility.Visible);
        list.BluetoothText.Text.Should().Be(text);
        list.BluetoothButton.Visibility.Should().Be(link ? Visibility.Visible : Visibility.Collapsed);
        scan.Dispose();
    });
}

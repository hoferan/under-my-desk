using FluentAssertions;
using UnderMyDesk.App.Ble;
using UnderMyDesk.App.Services;
using UnderMyDesk.App.Settings;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Pads.Protocols;

namespace UnderMyDesk.App.SmokeTests;

public class PadServiceTests
{
    const ulong Home = 0x545000274406;
    const ulong Office = 0x112233445566;

    static PadAdvertisement Ad(ulong address, string name = "URTM028") => new(address, name, [], -60);

    // Never started, so no Bluetooth: the tests call what the connection events would call.
    static (PadService Pads, AppSettings Settings, Func<int> Saves) NewService(params PadEntry[] pads)
    {
        var settings = new AppSettings { Pads = pads };
        var saves = 0;
        return (new PadService(settings, () => ++saves > 0), settings, () => saves);
    }

    sealed class FakeConnection(IReadOnlyCollection<PadEntry> pads) : IPadConnection
    {
        public IReadOnlyCollection<PadEntry> Pads { get; private set; } = pads;
        public bool Disposed { get; private set; }
        public ulong? ActiveAddress { get; set; }
        public event Action<ulong, PadFrame>? FrameReceived;
        public event Action<ulong?>? ConnectionChanged;
        public event Action<ulong, IPadProtocol, PadDeviceInfo>? Identified;
        public event Action<ulong>? Unsupported;

        public void SetPads(IReadOnlyCollection<PadEntry> pads) => Pads = pads;
        public Task RunAsync(CancellationToken ct) => Task.CompletedTask;

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }

        public void Connect(ulong address)
        {
            ActiveAddress = address;
            ConnectionChanged?.Invoke(address);
        }

        public void Send(ulong address, PadFrame frame) => FrameReceived?.Invoke(address, frame);
        public void Identify(ulong address) => Identified?.Invoke(address, Fff0Protocol.Instance, PadDeviceInfo.Empty);
        public void ReportUnsupported(ulong address) => Unsupported?.Invoke(address);
    }

    // Started, with fake connections in place of Bluetooth. Their events are posted to the dispatcher like real ones.
    static (PadService Pads, List<FakeConnection> Connections) StartService(params PadEntry[] pads)
    {
        var connections = new List<FakeConnection>();
        var service = new PadService(new AppSettings { Pads = pads }, () => true, list =>
        {
            var connection = new FakeConnection(list);
            connections.Add(connection);
            return connection;
        });
        service.Start();
        return (service, connections);
    }

    // Runs the events the fakes posted.
    static void Pump() => UiThread.Wait(TimeSpan.FromMilliseconds(20));

    // Waits for the service to stop. The xUnit analyzer flags a test that blocks on a task itself.
    static void Stop(PadService pads) => pads.DisposeAsync().AsTask().GetAwaiter().GetResult();

    [Fact]
    public void AddPad_appends_a_new_pad_and_saves_but_keeps_a_known_one() => UiThread.Run(() =>
    {
        var (pads, settings, saves) = NewService();
        var before = settings.Pads;

        pads.AddPad(Ad(Home)).Should().BeTrue();
        pads.AddPad(Ad(Office, "")).Should().BeTrue();
        pads.AddPad(Ad(Home, "renamed in the advert")).Should().BeTrue();

        settings.Pads.Select(p => (p.Address, p.LocalName)).Should().Equal((Home, "URTM028"), (Office, null));
        before.Should().BeEmpty("the list is replaced, never changed in place");
        saves().Should().Be(2);
        pads.DisplayName.Should().BeEmpty("two pads and none connected");
    });

    [Fact]
    public void RenamePad_sets_the_custom_name_and_blank_goes_back_to_the_automatic_one() => UiThread.Run(() =>
    {
        var (pads, settings, saves) = NewService(UiThread.Urtm028);

        pads.RenamePad(Home, "  Office  ");
        settings.Pads[0].CustomName.Should().Be("Office");
        pads.DisplayName.Should().Be("Office");
        pads.RenamePad(Home, "Office");
        saves().Should().Be(1, "an unchanged name is not saved again");

        pads.RenamePad(Home, "   ");
        settings.Pads[0].CustomName.Should().BeNull();
        pads.DisplayName.Should().Be("UREVO SpaceWalk E3S");
        settings.Pads[0].Should().Be(UiThread.Urtm028);
    });

    [Fact]
    public void Identified_fills_in_what_the_pad_reported_and_keeps_what_it_did_not() => UiThread.Run(() =>
    {
        var (pads, settings, _) = NewService(new PadEntry(Home) { LocalName = "URTM028", Firmware = "V1" });

        pads.OnIdentified(Home, Fff0Protocol.Instance, new PadDeviceInfo("UREVO", "URTM028", null));

        settings.Pads.Should().ContainSingle().Which.Should().Be(new PadEntry(Home)
        {
            LocalName = "URTM028", Manufacturer = "UREVO", Model = "URTM028", Firmware = "V1", ProtocolId = "fff0",
        });
    });

    [Fact]
    public void Connected_pad_names_the_service_and_removing_it_disconnects() => UiThread.Run(() =>
    {
        var office = new PadEntry(Office) { LocalName = "URTM028", CustomName = "Office" };
        var (pads, settings, _) = NewService(UiThread.Urtm028, office);
        var changed = new List<string?>();
        pads.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        pads.OnConnectionChanged(Office);
        pads.ConnectedPad.Should().Be(office);
        pads.DisplayName.Should().Be("Office");
        changed.Should().Contain(nameof(PadService.ConnectedPad));

        pads.RemovePad(Office);
        settings.Pads.Should().Equal(UiThread.Urtm028);
        pads.Connected.Should().BeFalse();
        pads.DisplayName.Should().Be("UREVO SpaceWalk E3S");
    });

    [Fact]
    public void Unsupported_pad_is_reported_until_a_pad_connects() => UiThread.Run(() =>
    {
        var (pads, _, _) = NewService(UiThread.Urtm028);

        pads.OnUnsupported(Home);
        pads.UnsupportedPad.Should().Be(UiThread.Urtm028);

        pads.OnConnectionChanged(Home);
        pads.UnsupportedPad.Should().BeNull();
    });

    [Fact]
    public void AddPad_that_cannot_be_saved_leaves_the_list_as_it_was() => UiThread.Run(() =>
    {
        var settings = new AppSettings { Pads = [UiThread.Urtm028] };
        var fail = true;
        var pads = new PadService(settings, () => !fail);

        pads.AddPad(Ad(Office)).Should().BeFalse();
        settings.Pads.Should().Equal(UiThread.Urtm028);

        fail = false;
        pads.AddPad(Ad(Office)).Should().BeTrue("a second try saves again");
        settings.Pads.Select(p => p.Address).Should().Equal(Home, Office);
    });

    [Fact]
    public void RestorePad_puts_the_entry_back_where_it_was() => UiThread.Run(() =>
    {
        var office = new PadEntry(Office) { LocalName = "URTM028", CustomName = "Office", Firmware = "V1" };
        var third = new PadEntry(0xAABBCCDDEEFF);
        var (pads, settings, saves) = NewService(UiThread.Urtm028, office, third);

        pads.RemovePad(Office);
        pads.RestorePad(office, 1);
        pads.RestorePad(office, 1);

        settings.Pads.Should().Equal(UiThread.Urtm028, office, third);
        saves().Should().Be(2, "restoring a pad that is in the list does nothing");
    });

    [Fact]
    public void Events_from_a_replaced_connection_are_dropped() => UiThread.Run(() =>
    {
        var office = new PadEntry(Office) { LocalName = "URTM028" };
        var (pads, connections) = StartService(UiThread.Urtm028, office);
        var frames = new List<ulong>();
        pads.FrameReceived += (address, _) => frames.Add(address);
        var first = connections.Should().ContainSingle().Subject;
        first.Connect(Home);
        first.Send(Home, new PadFrame(PadStatus.Running, 3, 10, 5, 0.2, 8));
        Pump();
        pads.ConnectedPad.Should().Be(UiThread.Urtm028);
        frames.Should().Equal(Home);

        pads.RemovePad(Home);
        connections.Should().HaveCount(2);
        first.Disposed.Should().BeTrue();
        pads.Connected.Should().BeFalse("removing the connected pad reports the disconnect at once");

        // Late events of the old connection, still on their way to the UI thread.
        first.Send(Office, new PadFrame(PadStatus.Running, 3, 11, 6, 0.2, 9));
        first.Identify(Office);
        first.ReportUnsupported(Office);
        first.Connect(Office);
        Pump();

        frames.Should().Equal(Home);
        pads.Connected.Should().BeFalse();
        pads.UnsupportedPad.Should().BeNull();
        pads.Find(Office)!.ProtocolId.Should().BeNull();

        connections[1].Connect(Office);
        Pump();
        pads.ConnectedPad.Should().Be(office);
        Stop(pads);
    });

    [Fact]
    public void Removing_another_pad_keeps_a_connection_in_progress() => UiThread.Run(() =>
    {
        var office = new PadEntry(Office) { LocalName = "URTM028" };
        var third = new PadEntry(0xAABBCCDDEEFF);
        var (pads, connections) = StartService(UiThread.Urtm028, office, third);
        var connection = connections.Single();
        // Seen and connecting, but ConnectionChanged has not come yet.
        connection.ActiveAddress = Office;

        pads.RemovePad(third.Address);

        connections.Should().ContainSingle("the handshake with the office pad goes on");
        connection.Disposed.Should().BeFalse();
        connection.Pads.Should().Equal(UiThread.Urtm028, office);

        pads.RemovePad(Office);
        connections.Should().HaveCount(2, "removing the pad being connected starts over");
        connection.Disposed.Should().BeTrue();
        connections[1].Pads.Should().Equal(UiThread.Urtm028);
        Stop(pads);
    });

    sealed class FakeBluetooth : IBluetoothWatch
    {
        public int Checks { get; private set; }
        public bool Disposed { get; private set; }
        public event Action<BluetoothState>? Changed;
        public void Check() => Checks++;
        public void Report(BluetoothState state) => Changed?.Invoke(state);
        public void Dispose() => Disposed = true;
    }

    [Fact]
    public void Restart_replaces_the_connection_and_checks_bluetooth_again() => UiThread.Run(() =>
    {
        var connections = new List<FakeConnection>();
        var bluetooth = new FakeBluetooth();
        var pads = new PadService(new AppSettings { Pads = [UiThread.Urtm028] }, () => true, list =>
        {
            var connection = new FakeConnection(list);
            connections.Add(connection);
            return connection;
        }, bluetooth);
        pads.Restart();
        connections.Should().BeEmpty("nothing restarts before the start");

        pads.Start();
        bluetooth.Checks.Should().Be(1);
        connections[0].Connect(Home);
        Pump();
        pads.Connected.Should().BeTrue();

        pads.Restart();
        Pump();

        connections.Should().HaveCount(2);
        connections[0].Disposed.Should().BeTrue();
        pads.Connected.Should().BeFalse();
        bluetooth.Checks.Should().Be(2);

        bluetooth.Report(BluetoothState.Off);
        Pump();
        pads.Bluetooth.Should().Be(BluetoothState.Off);

        Stop(pads);
        bluetooth.Disposed.Should().BeTrue();
        bluetooth.Report(BluetoothState.On);
        Pump();
        pads.Bluetooth.Should().Be(BluetoothState.Off, "a stopped service ignores late reports");
    });
}

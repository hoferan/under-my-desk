using FluentAssertions;
using UnderMyDesk.Core.Pads;

namespace UnderMyDesk.Core.Tests.Pads;

public class PadStateTextTests
{
    static PadFacts Facts(int pads = 1, string name = "Office", BluetoothState bluetooth = BluetoothState.On,
        bool connected = false, bool unsupported = false, bool walkOpen = false, bool walking = false,
        TimeOnly? endsAt = null) =>
        new(pads, name, bluetooth, connected, unsupported, walkOpen, walking, endsAt);

    [Fact]
    public void Without_pads_it_offers_to_add_one()
    {
        var message = PadStateText.Describe(Facts(pads: 0, name: ""));

        message.Should().Be(new PadStateMessage(PadState.NoPad, "No pad yet.", "No pad yet", PadAction.AddPad));
        PadStateText.ActionText(message.Action).Should().Be("Add pad");
    }

    [Fact]
    public void Bluetooth_off_links_to_the_settings()
    {
        var message = PadStateText.Describe(Facts(bluetooth: BluetoothState.Off));

        message.Should().Be(new PadStateMessage(PadState.BluetoothOff, "Bluetooth is off.", "Bluetooth is off",
            PadAction.OpenBluetoothSettings));
        PadStateText.ActionText(message.Action).Should().Be("Open Bluetooth settings");
    }

    [Fact]
    public void No_bluetooth_le_has_nothing_to_offer()
    {
        PadStateText.Describe(Facts(bluetooth: BluetoothState.Unavailable)).Should().Be(new PadStateMessage(
            PadState.BluetoothUnavailable, "This PC has no Bluetooth LE.", "No Bluetooth LE", PadAction.None));
    }

    [Theory]
    [InlineData(BluetoothState.Off, PadState.BluetoothOff)]
    [InlineData(BluetoothState.Unavailable, PadState.BluetoothUnavailable)]
    public void Bluetooth_problems_come_before_a_missing_pad(BluetoothState bluetooth, PadState expected) =>
        PadStateText.State(Facts(pads: 0, name: "", bluetooth: bluetooth)).Should().Be(expected);

    [Theory]
    [InlineData(BluetoothState.On)]
    [InlineData(BluetoothState.Unknown)]
    public void A_known_pad_that_is_not_connected_is_looked_for(BluetoothState bluetooth)
    {
        PadStateText.Describe(Facts(bluetooth: bluetooth)).Should().Be(new PadStateMessage(PadState.Looking,
            "Looking for Office. Is the pad on? If its phone app is open, close it.", "Looking for Office",
            PadAction.None));
    }

    [Fact]
    public void Several_pads_without_a_name_are_looked_for_together()
    {
        var message = PadStateText.Describe(Facts(pads: 2, name: ""));

        message.State.Should().Be(PadState.Looking);
        message.Text.Should().Be("Looking for your pads. Is one of them on? If its phone app is open, close it.");
        message.Short.Should().Be("Looking for your pads");
    }

    [Fact]
    public void Connected_and_idle_asks_for_the_belt()
    {
        PadStateText.Describe(Facts(connected: true)).Should().Be(new PadStateMessage(PadState.Connected,
            "Office is connected. Start the belt to begin a walk.", "Office is connected", PadAction.None));
    }

    [Fact]
    public void Connected_and_walking_says_so_in_short()
    {
        PadStateText.Describe(Facts(connected: true, walkOpen: true, walking: true)).Short
            .Should().Be("Walking on Office");
    }

    [Fact]
    public void Connected_wins_over_old_bluetooth_and_unsupported_facts()
    {
        PadStateText.State(Facts(connected: true, unsupported: true, bluetooth: BluetoothState.Off))
            .Should().Be(PadState.Connected);
    }

    [Fact]
    public void Unsupported_pad_is_named()
    {
        PadStateText.Describe(Facts(unsupported: true)).Should().Be(new PadStateMessage(PadState.Unsupported,
            "Office isn't supported yet.", "Office isn't supported yet", PadAction.HowToAddPad));
        PadStateText.ActionText(PadAction.HowToAddPad).Should().Be("How to add a pad");
    }

    [Fact]
    public void Open_walk_without_a_pad_is_a_lost_connection_with_its_end_time()
    {
        var message = PadStateText.Describe(Facts(walkOpen: true, endsAt: new TimeOnly(10, 52)));

        message.Should().Be(new PadStateMessage(PadState.ConnectionLost,
            "The walk ends at 10:52 unless Office comes back.", "Connection lost", PadAction.None));
    }

    [Fact]
    public void Lost_connection_without_an_end_time_or_name_still_explains_the_rule()
    {
        PadStateText.Describe(Facts(pads: 2, name: "", walkOpen: true)).Text
            .Should().Be("The walk ends 10 minutes after your last step unless the pad comes back.");
    }

    [Fact]
    public void Lost_connection_with_bluetooth_off_says_so_and_links_to_the_settings()
    {
        var message = PadStateText.Describe(Facts(walkOpen: true, bluetooth: BluetoothState.Off,
            endsAt: new TimeOnly(9, 5)));

        message.State.Should().Be(PadState.ConnectionLost);
        message.Text.Should().Be("Bluetooth is off. The walk ends at 09:05 unless Office comes back.");
        message.Action.Should().Be(PadAction.OpenBluetoothSettings);
    }

    [Theory]
    [InlineData(BluetoothState.Off, "Bluetooth is off. Turn it on to find your pad.")]
    [InlineData(BluetoothState.Unavailable, "This PC has no Bluetooth LE.")]
    [InlineData(BluetoothState.On, null)]
    [InlineData(BluetoothState.Unknown, null)]
    public void Scan_problem_names_the_bluetooth_state(BluetoothState bluetooth, string? expected) =>
        PadStateText.ScanProblem(bluetooth).Should().Be(expected);
}

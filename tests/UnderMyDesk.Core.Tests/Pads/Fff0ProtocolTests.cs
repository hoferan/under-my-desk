using FluentAssertions;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Pads.Protocols;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.Core.Tests.Pads;

public class Fff0ProtocolTests
{
    static readonly Fff0Protocol P = Fff0Protocol.Instance;
    static readonly Guid Fff0 = Guid.Parse("0000fff0-0000-1000-8000-00805f9b34fb");
    static readonly Guid Ftms = Guid.Parse("00001826-0000-1000-8000-00805f9b34fb");

    const string RunningFrame = "02510314004910E7004D065513000000004803";

    [Fact]
    public void Decode_running_frame_from_URTM028_with_the_console_in_km()
    {
        var f = P.Decode(Convert.FromHexString(RunningFrame), DistanceUnit.Kilometre)!;
        f.Status.Should().Be(PadStatus.Running);
        f.SpeedKmh.Should().BeApproximately(2.0, 0.001);
        f.ElapsedSec.Should().Be(4169);
        f.DistanceM.Should().BeApproximately(2310, 0.1);
        f.Kcal.Should().BeApproximately(161.3, 0.01);
        f.Steps.Should().Be(4949);
        f.HasCounters.Should().BeTrue();
    }

    [Fact]
    public void Decode_running_frame_with_the_console_in_miles_converts_speed_and_distance_only()
    {
        var f = P.Decode(Convert.FromHexString(RunningFrame), DistanceUnit.Mile)!;
        f.SpeedKmh.Should().BeApproximately(3.2187, 0.001);
        f.DistanceM.Should().BeApproximately(3717.6, 0.1);
        f.ElapsedSec.Should().Be(4169);
        f.Kcal.Should().BeApproximately(161.3, 0.01);
        f.Steps.Should().Be(4949);
    }

    // The console of a URTM028 set to km showed 2.5 KMH while the app, reading miles, showed 4.0 km/h (#35).
    [Theory]
    [InlineData(DistanceUnit.Kilometre, 2.5)]
    [InlineData(DistanceUnit.Mile, 4.0234)]
    public void Decode_speed_follows_the_console_unit(DistanceUnit unit, double kmh)
    {
        var frame = Convert.FromHexString("02510319000000000000000000000000000003");
        P.Decode(frame, unit)!.SpeedKmh.Should().BeApproximately(kmh, 0.001);
    }

    [Fact]
    public void Decode_25_byte_frame_uses_same_offsets()
    {
        var hex = RunningFrame[..26] + new string('0', 22) + "03";
        var bytes = Convert.FromHexString(hex);
        bytes.Should().HaveCount(25);
        var f = P.Decode(bytes, DistanceUnit.Kilometre)!;
        f.Steps.Should().Be(4949);
        f.ElapsedSec.Should().Be(4169);
    }

    [Fact]
    public void Decode_idle_short_frame_gives_status_only()
    {
        var f = P.Decode(Convert.FromHexString("025100010803"), DistanceUnit.Kilometre)!;
        f.Should().Be(new PadFrame(PadStatus.Idle, null, null, null, null, null));
        f.HasCounters.Should().BeFalse();
    }

    [Theory]
    [InlineData(0x00, PadStatus.Idle)]
    [InlineData(0x01, PadStatus.Stopped)]
    [InlineData(0x02, PadStatus.Countdown)]
    [InlineData(0x03, PadStatus.Running)]
    [InlineData(0x04, PadStatus.Pausing)]
    [InlineData(0x0A, PadStatus.Paused)]
    public void Decode_maps_each_status_byte(byte wire, PadStatus status) =>
        P.Decode([0x02, 0x51, wire, 0x01, 0x08, 0x03], DistanceUnit.Kilometre)!.Status.Should().Be(status);

    [Fact]
    public void Decode_handshake_ack_returns_null()
        => P.Decode(Convert.FromHexString("0250030000020F03"), DistanceUnit.Kilometre).Should().BeNull();

    [Theory]
    [InlineData("")]
    [InlineData("0251")]
    [InlineData("FFFFFFFF")]
    [InlineData("02510314004910")]
    public void Decode_garbage_or_truncated_returns_null(string hex)
    {
        var bytes = Convert.FromHexString(hex);
        PadFrame? result = null;
        var act = () => result = P.Decode(bytes, DistanceUnit.Kilometre);
        act.Should().NotThrow();
        result.Should().BeNull();
    }

    [Fact]
    public void Decode_unknown_status_byte_maps_to_Unknown()
    {
        var f = P.Decode(Convert.FromHexString("025107010803"), DistanceUnit.Kilometre)!;
        f.Status.Should().Be(PadStatus.Unknown);
        f.SpeedKmh.Should().BeNull();
        f.ElapsedSec.Should().BeNull();
        f.DistanceM.Should().BeNull();
        f.Kcal.Should().BeNull();
        f.Steps.Should().BeNull();
    }

    [Fact]
    public void Handshake_frames_are_exact_and_not_shared()
    {
        P.Handshake.Should().HaveCount(2);
        P.Handshake[0].Should().Equal(0x02, 0x51, 0x0B, 0x03);
        P.Handshake[1].Should().Equal(0x02, 0x50, 0x03, 0x09, 0x03);

        P.Handshake[0][0] = 0xFF;
        P.Handshake[0].Should().Equal(0x02, 0x51, 0x0B, 0x03);
    }

    [Fact]
    public void Uuids_are_16_bit_ids_on_the_bluetooth_base()
    {
        P.Id.Should().Be("fff0");
        P.Service.Should().Be(Fff0);
        P.Notify.Should().Be(Guid.Parse("0000fff1-0000-1000-8000-00805f9b34fb"));
        P.Write.Should().Be(Guid.Parse("0000fff2-0000-1000-8000-00805f9b34fb"));
    }

    [Theory]
    [InlineData("URTM028")]
    [InlineData("urtm059")]
    public void Is_advertised_by_a_URTM_name_alone(string name) =>
        P.IsAdvertisedBy(Ad(name)).Should().BeTrue();

    [Fact]
    public void Is_advertised_by_FFF0_in_the_advert() =>
        P.IsAdvertisedBy(Ad("", Fff0)).Should().BeTrue();

    [Fact]
    public void Is_advertised_by_the_nameless_FTMS_advert_of_a_passive_scan() =>
        P.IsAdvertisedBy(Ad("", Ftms)).Should().BeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("Forerunner 265")]
    [InlineData("XURTM")]
    public void Is_not_advertised_by_other_devices(string name) =>
        P.IsAdvertisedBy(Ad(name, BluetoothUuid.FromShortId(0x180D))).Should().BeFalse();

    static PadAdvertisement Ad(string name, params Guid[] services) => new(0x545000274406, name, services, -60);
}

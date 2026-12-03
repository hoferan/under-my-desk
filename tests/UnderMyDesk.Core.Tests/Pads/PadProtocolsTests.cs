using System.Text;
using FluentAssertions;
using UnderMyDesk.Core.Pads;
using UnderMyDesk.Core.Pads.Protocols;

namespace UnderMyDesk.Core.Tests.Pads;

public class PadProtocolsTests
{
    static readonly Guid Fff0 = BluetoothUuid.FromShortId(0xFFF0);
    static readonly Guid HeartRate = BluetoothUuid.FromShortId(0x180D);

    [Fact]
    public void All_starts_with_fff0_and_has_unique_ids()
    {
        PadProtocols.All[0].Should().BeSameAs(Fff0Protocol.Instance);
        PadProtocols.All.Select(p => p.Id).Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData("fff0")]
    [InlineData("FFF0")]
    public void ById_finds_a_protocol_ignoring_case(string id) =>
        PadProtocols.ById(id).Should().BeSameAs(Fff0Protocol.Instance);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ftms")]
    public void ById_returns_null_for_unknown_ids(string? id) => PadProtocols.ById(id).Should().BeNull();

    [Fact]
    public void IsPad_lists_the_URTM028_by_its_name_from_an_active_scan() =>
        PadProtocols.IsPad(Ad("URTM028")).Should().BeTrue();

    [Fact]
    public void IsPad_lists_the_URTM028_by_its_nameless_FTMS_advert_from_a_passive_scan() =>
        PadProtocols.IsPad(Ad("", BluetoothUuid.Ftms)).Should().BeTrue();

    [Fact]
    public void IsPad_skips_other_devices() =>
        PadProtocols.IsPad(Ad("Polar H10", HeartRate)).Should().BeFalse();

    [Fact]
    public void Preferred_takes_the_saved_protocol_first() =>
        PadProtocols.Preferred("fff0", null, "KS-F0").Should().BeSameAs(Fff0Protocol.Instance);

    [Theory]
    [InlineData("URTM028", null)]
    [InlineData(null, "URTM028")]
    [InlineData("other", "urtm028")]
    public void Preferred_falls_back_to_a_known_model(string? model, string? localName) =>
        PadProtocols.Preferred(null, model, localName).Should().BeSameAs(Fff0Protocol.Instance);

    [Fact]
    public void Preferred_ignores_an_unknown_saved_id() =>
        PadProtocols.Preferred("gone", "URTM028", null).Should().BeSameAs(Fff0Protocol.Instance);

    [Fact]
    public void Preferred_is_null_when_the_services_must_decide() =>
        PadProtocols.Preferred(null, "URTM059", "URTM059").Should().BeNull();

    [Fact]
    public void ForServices_picks_the_protocol_whose_service_the_pad_has()
    {
        // The URTM028's GATT layout: FTMS is there too, but only FFF0 sends usable data.
        var services = new[] { PadDeviceInfo.Service, Fff0, BluetoothUuid.FromShortId(0xFEE0), BluetoothUuid.Ftms };
        PadProtocols.ForServices(services).Should().BeSameAs(Fff0Protocol.Instance);
    }

    [Fact]
    public void ForServices_returns_null_when_no_protocol_matches() =>
        PadProtocols.ForServices([PadDeviceInfo.Service, BluetoothUuid.Ftms, HeartRate]).Should().BeNull();

    [Fact]
    public void Device_info_uuids_are_the_standard_ones()
    {
        PadDeviceInfo.Service.Should().Be(Guid.Parse("0000180a-0000-1000-8000-00805f9b34fb"));
        PadDeviceInfo.ManufacturerName.Should().Be(Guid.Parse("00002a29-0000-1000-8000-00805f9b34fb"));
        PadDeviceInfo.ModelNumber.Should().Be(Guid.Parse("00002a24-0000-1000-8000-00805f9b34fb"));
        PadDeviceInfo.FirmwareRevision.Should().Be(Guid.Parse("00002a26-0000-1000-8000-00805f9b34fb"));
    }

    [Theory]
    [InlineData("UREVO", "UREVO")]
    [InlineData("V90.04.11\0\0", "V90.04.11")]
    [InlineData(" URTM028 ", "URTM028")]
    [InlineData("\0\0", null)]
    [InlineData("", null)]
    public void Device_info_strings_are_trimmed(string raw, string? expected) =>
        PadDeviceInfo.ReadString(Encoding.UTF8.GetBytes(raw)).Should().Be(expected);

    [Fact]
    public void Uuids_are_described_short_when_they_are_16_bit()
    {
        BluetoothUuid.Describe(BluetoothUuid.FromShortId(0xFFF1)).Should().Be("FFF1");
        BluetoothUuid.Describe(BluetoothUuid.Ftms).Should().Be("1826");
        var vendor = Guid.Parse("0000fff1-0000-1000-8000-00805f9b34fc");
        BluetoothUuid.Describe(vendor).Should().Be("0000fff1-0000-1000-8000-00805f9b34fc");
    }

    static PadAdvertisement Ad(string name, params Guid[] services) => new(0x545000274406, name, services, -60);
}

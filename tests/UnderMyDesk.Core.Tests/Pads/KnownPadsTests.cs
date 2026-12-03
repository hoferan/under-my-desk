using FluentAssertions;
using UnderMyDesk.Core.Pads;

namespace UnderMyDesk.Core.Tests.Pads;

public class KnownPadsTests
{
    const ulong Address = 0x545000274406;

    [Theory]
    [InlineData("URTM028")]
    [InlineData("urtm028")]
    [InlineData(" URTM028 ")]
    public void Find_matches_the_model_ignoring_case_and_blanks(string model)
    {
        var pad = KnownPads.Find(model)!;
        pad.Brand.Should().Be("UREVO");
        pad.Product.Should().Be("SpaceWalk E3S");
        pad.ProtocolId.Should().Be("fff0");
        pad.Name.Should().Be("UREVO SpaceWalk E3S");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("URTM059")]
    [InlineData("URTM0280")]
    public void Find_returns_null_for_unknown_models(string? model) => KnownPads.Find(model).Should().BeNull();

    [Fact]
    public void Every_known_pad_names_a_registered_protocol() =>
        KnownPads.All.Should().OnlyContain(p => PadProtocols.ById(p.ProtocolId) != null);

    [Theory]
    // The custom name wins over everything.
    [InlineData(" Office ", "UREVO", "URTM028", "URTM028", "Office")]
    // A known model from 0x180A, or from the advertised name alone, gives the product name.
    [InlineData(null, "UREVO", "URTM028", "URTM028", "UREVO SpaceWalk E3S")]
    [InlineData(null, null, null, "URTM028", "UREVO SpaceWalk E3S")]
    [InlineData("  ", null, "urtm028", null, "UREVO SpaceWalk E3S")]
    // Unknown model: manufacturer and model from 0x180A.
    [InlineData(null, "UREVO", "URTM059", "URTM059", "UREVO URTM059")]
    // Only one of them: model, else advertised name.
    [InlineData(null, null, "URTM059", "Pad", "URTM059")]
    [InlineData(null, "UREVO", null, "URTM059", "URTM059")]
    [InlineData(null, null, null, "KS-F0", "KS-F0")]
    // Nothing known at all.
    [InlineData(null, "UREVO", null, null, "Walking pad")]
    [InlineData(null, null, null, "", "Walking pad")]
    public void DisplayName_picks_the_best_name(
        string? custom, string? manufacturer, string? model, string? localName, string expected) =>
        KnownPads.DisplayName(custom, manufacturer, model, localName).Should().Be(expected);

    [Theory]
    [InlineData("URTM028", "URTM028", "URTM028 · 54:50:00:27:44:06")]
    [InlineData("URTM028", "Something", "URTM028 · 54:50:00:27:44:06")]
    [InlineData(null, "URTM059", "URTM059 · 54:50:00:27:44:06")]
    [InlineData(" ", "", "54:50:00:27:44:06")]
    [InlineData(null, null, "54:50:00:27:44:06")]
    public void Details_shows_model_or_name_and_the_address(string? model, string? localName, string expected) =>
        KnownPads.Details(Address, model, localName).Should().Be(expected);

    [Theory]
    [InlineData(0x545000274406UL, "54:50:00:27:44:06")]
    [InlineData(0x0000000000ABUL, "00:00:00:00:00:AB")]
    [InlineData(0xFFFFFFFFFFFFUL, "FF:FF:FF:FF:FF:FF")]
    public void FormatAddress_gives_six_hex_pairs(ulong address, string expected) =>
        KnownPads.FormatAddress(address).Should().Be(expected);
}

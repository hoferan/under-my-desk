using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.Core.Tests.Units;

public class UnitPrefsTests
{
    static readonly UnitPrefs Metric = new();
    static readonly UnitPrefs Imperial = new(DistanceUnit.Mile);

    [Fact]
    public void Defaults_are_kilometres_and_kcal()
    {
        Metric.Distance.Should().Be(DistanceUnit.Kilometre);
        Metric.Energy.Should().Be(EnergyUnit.Kcal);
    }

    [Theory]
    [InlineData(true, DistanceUnit.Kilometre)]
    [InlineData(false, DistanceUnit.Mile)]
    public void DefaultFor_picks_miles_where_the_region_is_not_metric(bool isMetric, DistanceUnit expected)
    {
        var prefs = UnitPrefs.DefaultFor(isMetric);
        prefs.Distance.Should().Be(expected);
        prefs.Energy.Should().Be(EnergyUnit.Kcal);
    }

    [Fact]
    public void Labels_follow_the_distance_unit()
    {
        Metric.SpeedLabel.Should().Be("km/h");
        Metric.DistanceLabel.Should().Be("km");
        Imperial.SpeedLabel.Should().Be("mph");
        Imperial.DistanceLabel.Should().Be("mi");
    }

    [Theory]
    [InlineData(EnergyUnit.Kcal, "kcal")]
    [InlineData(EnergyUnit.Kilojoule, "kJ")]
    [InlineData(EnergyUnit.Beer, "beers")]
    public void EnergyLabel_names_the_unit(EnergyUnit unit, string label) =>
        new UnitPrefs(Energy: unit).EnergyLabel.Should().Be(label);

    [Theory]
    [InlineData(0, "0.0")]
    [InlineData(3.2, "3.2")]
    [InlineData(3.25, "3.3")]
    [InlineData(12, "12.0")]
    public void FormatSpeed_in_kmh_has_one_decimal(double kmh, string text) =>
        Metric.FormatSpeed(kmh).Should().Be(text);

    [Theory]
    [InlineData(0, "0.0")]
    [InlineData(1.609344, "1.0")]
    [InlineData(3.2, "2.0")]
    [InlineData(6, "3.7")]
    public void FormatSpeed_in_mph_converts(double kmh, string text) =>
        Imperial.FormatSpeed(kmh).Should().Be(text);

    [Fact]
    public void SpeedValue_converts_for_the_sparkline()
    {
        Metric.SpeedValue(3.2).Should().Be(3.2);
        Imperial.SpeedValue(1.609344).Should().BeApproximately(1, 1e-12);
        Imperial.SpeedValue(0).Should().Be(0);
    }

    [Theory]
    [InlineData(0, 2, "0.00")]
    [InlineData(2400, 2, "2.40")]
    [InlineData(2406, 2, "2.41")]
    [InlineData(1234567, 2, "1,234.57")]
    [InlineData(2450, 1, "2.5")]
    public void FormatDistance_in_km(double metres, int decimals, string text) =>
        Metric.FormatDistance(metres, decimals).Should().Be(text);

    [Theory]
    [InlineData(0, 2, "0.00")]
    [InlineData(1609.344, 2, "1.00")]
    [InlineData(3200, 2, "1.99")]
    [InlineData(5000, 1, "3.1")]
    public void FormatDistance_in_miles(double metres, int decimals, string text) =>
        Imperial.FormatDistance(metres, decimals).Should().Be(text);

    [Theory]
    [InlineData(EnergyUnit.Kcal, 0, "0")]
    [InlineData(EnergyUnit.Kcal, 95.4, "95")]
    [InlineData(EnergyUnit.Kcal, 95.5, "96")]
    [InlineData(EnergyUnit.Kcal, 1234, "1,234")]
    [InlineData(EnergyUnit.Kilojoule, 0, "0")]
    [InlineData(EnergyUnit.Kilojoule, 100, "418")]
    [InlineData(EnergyUnit.Kilojoule, 161, "674")]
    [InlineData(EnergyUnit.Kilojoule, 1000, "4,184")]
    [InlineData(EnergyUnit.Beer, 0, "0.0")]
    [InlineData(EnergyUnit.Beer, 140, "1.0")]
    [InlineData(EnergyUnit.Beer, 168, "1.2")]
    [InlineData(EnergyUnit.Beer, 1400, "10.0")]
    public void FormatEnergy_converts_and_rounds(EnergyUnit unit, double kcal, string text) =>
        new UnitPrefs(Energy: unit).FormatEnergy(kcal).Should().Be(text);

    [Theory]
    [InlineData("en-US", "3.2", "1,234.57", "1,234")]
    [InlineData("de-CH", "3.2", "1’234.57", "1’234")]
    [InlineData("de-DE", "3,2", "1.234,57", "1.234")]
    public void Numbers_follow_the_region(string culture, string speed, string distance, string energy)
    {
        var c = System.Globalization.CultureInfo.GetCultureInfo(culture);
        Metric.FormatSpeed(3.2, c).Should().Be(speed);
        Metric.FormatDistance(1234567, culture: c).Should().Be(distance);
        Metric.FormatEnergy(1234, c).Should().Be(energy);
    }

    [Fact]
    public void Numbers_in_fr_CH_have_a_decimal_comma_and_a_space_between_groups()
    {
        var c = System.Globalization.CultureInfo.GetCultureInfo("fr-CH");
        var space = c.NumberFormat.NumberGroupSeparator;
        Metric.FormatSpeed(3.2, c).Should().Be("3,2");
        Metric.FormatDistance(1234567, culture: c).Should().Be($"1{space}234,57");
        new UnitPrefs(Energy: EnergyUnit.Beer).FormatEnergy(168, c).Should().Be("1,2");
    }

    [Fact]
    public void Json_holds_only_the_two_units_as_strings()
    {
        var options = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter() } };
        var prefs = new UnitPrefs(DistanceUnit.Mile, EnergyUnit.Beer);

        var json = JsonSerializer.Serialize(prefs, options);

        json.Should().Be("""{"Distance":"Mile","Energy":"Beer"}""");
        JsonSerializer.Deserialize<UnitPrefs>(json, options).Should().Be(prefs);
    }
}

using System.Globalization;
using System.Text.Json.Serialization;

namespace UnderMyDesk.Core.Units;

/// <summary>
/// The units the UI shows. Walks, samples, the database and the CSV export stay metric (m, km/h, kcal); this converts
/// and labels them for display only.
/// </summary>
public sealed record UnitPrefs(DistanceUnit Distance = DistanceUnit.Kilometre, EnergyUnit Energy = EnergyUnit.Kcal)
{
    public const double MetresPerMile = 1609.344;
    public const double KilojoulesPerKcal = 4.184;

    /// <summary>A 330 ml bottle of lager.</summary>
    public const double KcalPerBeer = 140;

    /// <summary>Kilometres where the region uses the metric system, else miles; kcal either way.</summary>
    public static UnitPrefs DefaultFor(bool isMetric) =>
        new(isMetric ? DistanceUnit.Kilometre : DistanceUnit.Mile);

    [JsonIgnore]
    public string SpeedLabel => Distance == DistanceUnit.Mile ? "mph" : "km/h";

    [JsonIgnore]
    public string DistanceLabel => Distance == DistanceUnit.Mile ? "mi" : "km";

    /// <summary>"kcal", "kJ" or "beers".</summary>
    [JsonIgnore]
    public string EnergyLabel => Energy switch
    {
        EnergyUnit.Kilojoule => "kJ",
        EnergyUnit.Beer => "beers",
        _ => "kcal",
    };

    /// <summary>The speed in km/h or mph, for the sparkline.</summary>
    public double SpeedValue(double kmh) => Distance == DistanceUnit.Mile ? kmh * 1000 / MetresPerMile : kmh;

    public double DistanceValue(double metres) =>
        metres / (Distance == DistanceUnit.Mile ? MetresPerMile : 1000);

    public double EnergyValue(double kcal) => Energy switch
    {
        EnergyUnit.Kilojoule => kcal * KilojoulesPerKcal,
        EnergyUnit.Beer => kcal / KcalPerBeer,
        _ => kcal,
    };

    // The numbers below follow the culture, the current one when it is null: "3.2" in en-US, "3,2" in de-DE.

    /// <summary>"3.2"</summary>
    public string FormatSpeed(double kmh, IFormatProvider? culture = null) => SpeedValue(kmh).ToString("0.0", culture);

    /// <summary>"2.40" with the default two decimals, "1,234.56" with a group separator.</summary>
    public string FormatDistance(double metres, int decimals = 2, IFormatProvider? culture = null) =>
        DistanceValue(metres).ToString("N" + decimals.ToString(CultureInfo.InvariantCulture), culture);

    /// <summary>Whole kcal or kJ ("1,234"), beers with one decimal ("1.2").</summary>
    public string FormatEnergy(double kcal, IFormatProvider? culture = null) =>
        EnergyValue(kcal).ToString(Energy == EnergyUnit.Beer ? "N1" : "N0", culture);
}

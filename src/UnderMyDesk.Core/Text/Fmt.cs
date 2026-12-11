using System.Globalization;

namespace UnderMyDesk.Core.Text;

/// <summary>
/// Numbers, times and dates for the English UI in the regional format of Windows (Settings &gt; Time &amp; language
/// &gt; Region): separators, the 12 or 24 hour clock and the order of day and month follow the culture, the words
/// stay English. Each method takes the culture, the current one when it is null, so tests can pin it. Distance,
/// speed and energy go through <c>UnitPrefs</c>.
/// </summary>
public static class Fmt
{
    static readonly CultureInfo English = CultureInfo.InvariantCulture;

    /// <summary>"4,500" in en-US, "4’500" in de-CH, "4.500" in de-DE.</summary>
    public static string Steps(int steps, IFormatProvider? culture = null) => steps.ToString("N0", culture);

    /// <summary>The number and the noun, plural unless the number is 1: "1 step", "4,500 steps", "0 walks".</summary>
    public static string Count(int n, string noun, IFormatProvider? culture = null) =>
        $"{Steps(n, culture)} {(n == 1 ? noun : noun + "s")}";

    /// <summary>h:mm:ss</summary>
    public static string Duration(int sec) => string.Create(English, $"{sec / 3600}:{sec % 3600 / 60:00}:{sec % 60:00}");

    /// <summary>m:ss under an hour, h:mm:ss from there on: "32:14", "1:04:51"</summary>
    public static string Clock(int sec) =>
        sec < 3600 ? string.Create(English, $"{sec / 60}:{sec % 60:00}") : Duration(sec);

    /// <summary>Whole minutes, cut off: "40 min", "1 h 05 min", "6 h 52 min".</summary>
    public static string Hours(int sec) => HoursAndMinutes(sec / 60);

    /// <summary>Rounded to the nearest minute: "43 min", "1 h 11 min". <see cref="Hours"/> cuts off instead.</summary>
    public static string Minutes(int sec) => HoursAndMinutes((sec + 30) / 60);

    static string HoursAndMinutes(int min) =>
        min < 60 ? string.Create(English, $"{min} min") : string.Create(English, $"{min / 60} h {min % 60:00} min");

    /// <summary>A time of day in the culture's short pattern, with AM and PM in English: "06:13", "6:13 AM".</summary>
    public static string Time(DateTime time, IFormatProvider? culture = null)
    {
        var format = (DateTimeFormatInfo)DateTimeFormatInfo.GetInstance(culture).Clone();
        format.AMDesignator = "AM";
        format.PMDesignator = "PM";
        return time.ToString(format.ShortTimePattern, format);
    }

    /// <summary>
    /// A whole hour for a time axis, on the culture's clock: "08" and "18" on a 24-hour clock, "8 AM" and "6 PM" on a
    /// 12-hour one.
    /// </summary>
    public static string Hour(int hour, IFormatProvider? culture = null)
    {
        var pattern = DateTimeFormatInfo.GetInstance(culture).ShortTimePattern;
        if (pattern.Contains('h'))
            return string.Create(English, $"{(hour % 12 == 0 ? 12 : hour % 12)} {(hour % 24 < 12 ? "AM" : "PM")}");
        return hour.ToString(pattern.Contains("HH") ? "00" : "0", English);
    }

    /// <inheritdoc cref="Time(DateTime, IFormatProvider?)"/>
    public static string Time(TimeOnly time, IFormatProvider? culture = null) =>
        Time(DateTime.MinValue.Add(time.ToTimeSpan()), culture);

    /// <summary>The first day of the week in the culture: Monday in de-CH, Sunday in en-US.</summary>
    public static DayOfWeek FirstDayOfWeek(IFormatProvider? culture = null) =>
        DateTimeFormatInfo.GetInstance(culture).FirstDayOfWeek;

    /// <summary>True when the culture writes the month before the day, as en-US does.</summary>
    public static bool MonthFirst(IFormatProvider? culture = null)
    {
        var pattern = DateTimeFormatInfo.GetInstance(culture).ShortDatePattern;
        var month = pattern.IndexOf('M');
        var day = pattern.IndexOf('d');
        return month >= 0 && day >= 0 && month < day;
    }

    /// <summary>"Friday, 4 December" or "Friday, December 4", with the year: "Friday, 4 December 2026".</summary>
    public static string LongDay(DateOnly day, bool withYear = false, IFormatProvider? culture = null) =>
        MonthFirst(culture)
            ? day.ToString(withYear ? "dddd, MMMM d, yyyy" : "dddd, MMMM d", English)
            : day.ToString(withYear ? "dddd, d MMMM yyyy" : "dddd, d MMMM", English);

    /// <summary>"Fri 4 Dec" or "Fri Dec 4".</summary>
    public static string ShortDay(DateOnly day, IFormatProvider? culture = null) =>
        day.ToString(MonthFirst(culture) ? "ddd MMM d" : "ddd d MMM", English);

    /// <summary>"4 Dec" or "Dec 4", with the year: "4 Dec 2026" or "Dec 4, 2026".</summary>
    public static string DayMonth(DateOnly day, bool withYear = false, IFormatProvider? culture = null) =>
        MonthFirst(culture)
            ? day.ToString(withYear ? "MMM d, yyyy" : "MMM d", English)
            : day.ToString(withYear ? "d MMM yyyy" : "d MMM", English);

    /// <summary>"4 December 2026" or "December 4, 2026".</summary>
    public static string Date(DateOnly day, IFormatProvider? culture = null) =>
        day.ToString(MonthFirst(culture) ? "MMMM d, yyyy" : "d MMMM yyyy", English);

    /// <summary>"December 2026".</summary>
    public static string MonthYear(DateOnly day) => day.ToString("MMMM yyyy", English);
}

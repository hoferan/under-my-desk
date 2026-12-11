using System.Globalization;
using FluentAssertions;
using UnderMyDesk.Core.Text;

namespace UnderMyDesk.Core.Tests.Text;

public class FmtTests
{
    static CultureInfo C(string name) => CultureInfo.GetCultureInfo(name);

    // fr-CH groups with a narrow no-break space; the test takes it from the culture, as ICU versions may differ.
    static readonly string FrenchSpace = C("fr-CH").NumberFormat.NumberGroupSeparator;

    [Theory]
    [InlineData(0, "0 min")]
    [InlineData(2459, "40 min")]
    [InlineData(3599, "59 min")]
    [InlineData(3600, "1 h 00 min")]
    [InlineData(3959, "1 h 05 min")]
    [InlineData(24720, "6 h 52 min")]
    public void Hours_cut_off_to_the_minute(int sec, string expected) => Fmt.Hours(sec).Should().Be(expected);

    [Theory]
    [InlineData(2570, "43 min")]
    [InlineData(3570, "1 h 00 min")]
    [InlineData(3870, "1 h 05 min")]
    public void Minutes_round_to_the_minute(int sec, string expected) => Fmt.Minutes(sec).Should().Be(expected);

    [Theory]
    [InlineData(0, "walking day", "0 walking days")]
    [InlineData(1, "walking day", "1 walking day")]
    [InlineData(1, "step", "1 step")]
    [InlineData(4500, "step", "4,500 steps")]
    [InlineData(312, "walk", "312 walks")]
    public void Count_says_one_or_many(int n, string noun, string expected) =>
        Fmt.Count(n, noun, C("en-US")).Should().Be(expected);

    [Theory]
    [InlineData("en-US", "10,000")]
    [InlineData("de-CH", "10’000")]
    [InlineData("de-DE", "10.000")]
    public void Steps_use_the_group_separator_of_the_region(string culture, string expected) =>
        Fmt.Steps(10000, C(culture)).Should().Be(expected);

    [Fact]
    public void Steps_in_fr_CH_are_grouped_with_a_space()
    {
        char.IsWhiteSpace(FrenchSpace, 0).Should().BeTrue();
        Fmt.Steps(10000, C("fr-CH")).Should().Be($"10{FrenchSpace}000");
        Fmt.Count(4500, "step", C("fr-CH")).Should().Be($"4{FrenchSpace}500 steps");
    }

    [Fact]
    public void Without_a_culture_the_current_one_counts()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = C("de-DE");
            Fmt.Steps(12345).Should().Be("12.345");
            Fmt.Time(new TimeOnly(6, 13)).Should().Be("06:13");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("en-US", "6:13 AM", "6:05 PM")]
    [InlineData("de-CH", "06:13", "18:05")]
    [InlineData("de-DE", "06:13", "18:05")]
    [InlineData("fr-CH", "06:13", "18:05")]
    public void Times_use_the_short_time_of_the_region(string culture, string morning, string evening)
    {
        Fmt.Time(new DateTime(2026, 12, 4, 6, 13, 40), C(culture)).Should().Be(morning);
        Fmt.Time(new TimeOnly(18, 5), C(culture)).Should().Be(evening);
    }

    [Theory]
    [InlineData("en-US", 8, "8 AM")]
    [InlineData("en-US", 12, "12 PM")]
    [InlineData("en-US", 18, "6 PM")]
    [InlineData("en-US", 0, "12 AM")]
    [InlineData("de-CH", 8, "08")]
    [InlineData("de-CH", 18, "18")]
    [InlineData("fr-CH", 8, "08")]
    public void Hours_follow_the_clock_of_the_region(string culture, int hour, string expected) =>
        Fmt.Hour(hour, C(culture)).Should().Be(expected);

    [Fact]
    public void AM_and_PM_stay_English()
    {
        var korean = C("ko-KR");
        korean.DateTimeFormat.ShortTimePattern.Should().Contain("tt");
        Fmt.Time(new TimeOnly(18, 5), korean).Should().Contain("PM");
    }

    [Theory]
    [InlineData("en-US", DayOfWeek.Sunday)]
    [InlineData("de-CH", DayOfWeek.Monday)]
    [InlineData("de-DE", DayOfWeek.Monday)]
    [InlineData("fr-CH", DayOfWeek.Monday)]
    public void The_week_starts_where_the_region_starts_it(string culture, DayOfWeek first) =>
        Fmt.FirstDayOfWeek(C(culture)).Should().Be(first);

    [Theory]
    [InlineData("en-US", "Friday, December 4", "Friday, December 4, 2026", "Fri Dec 4", "Dec 4", "Dec 4, 2026",
        "December 4, 2026")]
    [InlineData("de-CH", "Friday, 4 December", "Friday, 4 December 2026", "Fri 4 Dec", "4 Dec", "4 Dec 2026",
        "4 December 2026")]
    [InlineData("de-DE", "Friday, 4 December", "Friday, 4 December 2026", "Fri 4 Dec", "4 Dec", "4 Dec 2026",
        "4 December 2026")]
    [InlineData("fr-CH", "Friday, 4 December", "Friday, 4 December 2026", "Fri 4 Dec", "4 Dec", "4 Dec 2026",
        "4 December 2026")]
    public void Dates_keep_English_names_in_the_order_of_the_region(string culture, string longDay,
        string longDayWithYear, string shortDay, string dayMonth, string dayMonthWithYear, string date)
    {
        var day = new DateOnly(2026, 12, 4);
        var c = C(culture);
        Fmt.LongDay(day, culture: c).Should().Be(longDay);
        Fmt.LongDay(day, withYear: true, culture: c).Should().Be(longDayWithYear);
        Fmt.ShortDay(day, c).Should().Be(shortDay);
        Fmt.DayMonth(day, culture: c).Should().Be(dayMonth);
        Fmt.DayMonth(day, withYear: true, culture: c).Should().Be(dayMonthWithYear);
        Fmt.Date(day, c).Should().Be(date);
        Fmt.MonthYear(day).Should().Be("December 2026");
    }

    [Fact]
    public void A_year_first_region_puts_the_month_before_the_day() =>
        Fmt.MonthFirst(C("ja-JP")).Should().BeTrue();
}

using FluentAssertions;
using UnderMyDesk.App.ViewModels;
using UnderMyDesk.Core.Stats;

namespace UnderMyDesk.App.SmokeTests;

public class HistoryTitleTests
{
    static readonly DateOnly Today = new(2026, 12, 3);

    [Theory]
    [InlineData(2026, 12, 3, "This week, 30 Nov to 6 Dec")]
    [InlineData(2026, 11, 26, "Last week, 23 Nov to 29 Nov")]
    [InlineData(2026, 11, 19, "16 Nov to 22 Nov")]
    [InlineData(2025, 11, 19, "17 Nov to 23 Nov 2025")]
    [InlineData(2025, 12, 31, "29 Dec 2025 to 4 Jan 2026")]
    public void Week_titles(int year, int month, int day, string expected) =>
        HistoryViewModel.Title(Period.Containing(PeriodKind.Week, new DateOnly(year, month, day)), Today)
            .Should().Be(expected);

    [Fact]
    public void Month_title_is_month_and_year() =>
        HistoryViewModel.Title(Period.Containing(PeriodKind.Month, new DateOnly(2026, 11, 5)), Today)
            .Should().Be("November 2026");
}

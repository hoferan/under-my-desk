namespace UnderMyDesk.Core.Stats;

public enum PeriodKind
{
    Week,
    Month,
}

/// <summary>A week of seven days or a calendar month, as History shows it.</summary>
public readonly record struct Period(PeriodKind Kind, DateOnly First, DateOnly Last)
{
    /// <summary>The week or month that contains <paramref name="day"/>; a week starts on <paramref name="weekStart"/>.</summary>
    public static Period Containing(PeriodKind kind, DateOnly day, DayOfWeek weekStart = DayOfWeek.Monday)
    {
        if (kind == PeriodKind.Week)
        {
            var first = StatsCalculator.WeekStart(day, weekStart);
            return new Period(kind, first, first.AddDays(6));
        }
        var month = new DateOnly(day.Year, day.Month, 1);
        return new Period(kind, month, month.AddMonths(1).AddDays(-1));
    }

    // A week keeps its first day of the week.
    public Period Previous() =>
        Kind == PeriodKind.Week ? new Period(Kind, First.AddDays(-7), Last.AddDays(-7)) : Containing(Kind, First.AddDays(-1));

    public Period Next() =>
        Kind == PeriodKind.Week ? new Period(Kind, First.AddDays(7), Last.AddDays(7)) : Containing(Kind, Last.AddDays(1));

    public bool Contains(DateOnly day) => day >= First && day <= Last;

    /// <summary>False for the period that contains <paramref name="today"/> and any later one.</summary>
    public bool HasNext(DateOnly today) => Last < today;
}

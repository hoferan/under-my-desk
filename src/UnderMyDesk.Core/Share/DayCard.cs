using System.Globalization;
using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Text;
using UnderMyDesk.Core.Units;

namespace UnderMyDesk.Core.Share;

/// <summary>
/// The texts and the ring of the picture that Share on the Today page sends. It has no pad name and no time of day.
/// </summary>
public sealed record DayCard(string Date, string Steps, string GoalLabel, string GoalLine, bool IsGoalReached,
    double Progress, int Laps, string Time, string Distance, string DistanceUnit, string Energy, string EnergyUnit,
    string FileName, string Title)
{
    /// <summary>
    /// The card for <paramref name="day"/>. A goal below 1 counts as 1, as on the Today page. Numbers follow
    /// <paramref name="culture"/>, the current one when it is null.
    /// </summary>
    public static DayCard From(DayTotals day, int goal, UnitPrefs units, IFormatProvider? culture = null)
    {
        goal = Math.Max(1, goal);
        var remaining = goal - day.Steps;
        var goalLine = remaining > 0 ? $"{Fmt.Steps(remaining, culture)} to go"
            : remaining < 0 ? $"Goal reached, {Fmt.Steps(-remaining, culture)} over"
            : "Goal reached";
        // The ring as Today draws it: the share of the goal, then the share of the current lap once past it.
        var laps = GoalProgress.Laps(day.Steps, goal);
        var progress = laps.Completed == 0 ? StatsCalculator.GoalProgress(day.Steps, goal) : laps.Current;
        var date = Fmt.LongDay(day.Day, culture: culture);
        return new DayCard(
            Date: date,
            Steps: Fmt.Steps(day.Steps, culture),
            GoalLabel: $"of {Fmt.Count(goal, "step", culture)}",
            GoalLine: goalLine,
            IsGoalReached: remaining <= 0,
            Progress: progress,
            Laps: laps.Completed,
            Time: Fmt.Duration(day.ElapsedSec),
            Distance: units.FormatDistance(day.DistanceM, culture: culture),
            DistanceUnit: units.DistanceLabel,
            Energy: units.FormatEnergy(day.Kcal, culture),
            EnergyUnit: units.EnergyLabel,
            FileName: string.Create(CultureInfo.InvariantCulture, $"under-my-desk-{day.Day:yyyy-MM-dd}.png"),
            Title: $"My walk on {date}");
    }
}

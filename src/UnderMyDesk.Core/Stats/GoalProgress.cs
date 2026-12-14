using UnderMyDesk.Core.Text;

namespace UnderMyDesk.Core.Stats;

public enum GoalProgressState
{
    /// <summary>No steps yet: nothing to show.</summary>
    None,
    Normal,
    /// <summary>A walk is still open but its pad is gone.</summary>
    Paused,
}

/// <summary>
/// Today's steps counted in goals: <see cref="Completed"/> whole goals walked, and <see cref="Current"/>, the share
/// of the next one, from 0 up to but not including 1.
/// </summary>
public readonly record struct GoalLaps(int Completed, double Current)
{
    /// <summary>
    /// Past the goal the Today ring swaps two golds every lap: after an odd number of laps the goal gold is
    /// underneath and the new slats take the other gold, after an even number it is the other way round.
    /// </summary>
    public bool GoalUnderneath => Completed % 2 == 1;
}

/// <summary>Today's steps toward the daily goal, for the taskbar button and the Today ring.</summary>
public static class GoalProgress
{
    /// <summary>Steps as a share of the goal, from 0 to 1. A goal of 0 counts as reached.</summary>
    public static double Value(int steps, int goal) =>
        steps <= 0 ? 0 : goal <= 0 ? 1 : Math.Min(1, (double)steps / goal);

    /// <summary>Steps as laps of the goal. No steps, or a goal of 0 or less, gives no laps.</summary>
    public static GoalLaps Laps(int steps, int goal) =>
        steps <= 0 || goal <= 0 ? new GoalLaps(0, 0)
        : new GoalLaps(steps / goal, (double)(steps % goal) / goal);

    public static GoalProgressState State(int steps, bool walkOpen, bool connected) =>
        steps <= 0 ? GoalProgressState.None
        : walkOpen && !connected ? GoalProgressState.Paused
        : GoalProgressState.Normal;

    /// <summary>"7,500 of 10,000 steps · Walking on Office", with the short pad state as <paramref name="status"/>.</summary>
    public static string Description(int steps, int goal, string? status, IFormatProvider? culture = null)
    {
        var text = $"{Fmt.Steps(steps, culture)} of {Fmt.Steps(goal, culture)} steps";
        return string.IsNullOrEmpty(status) ? text : $"{text} · {status}";
    }
}

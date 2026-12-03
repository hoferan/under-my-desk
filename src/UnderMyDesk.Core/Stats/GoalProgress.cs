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

/// <summary>Today's steps toward the daily goal, for the taskbar button.</summary>
public static class GoalProgress
{
    /// <summary>Steps as a share of the goal, from 0 to 1. A goal of 0 counts as reached.</summary>
    public static double Value(int steps, int goal) =>
        steps <= 0 ? 0 : goal <= 0 ? 1 : Math.Min(1, (double)steps / goal);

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

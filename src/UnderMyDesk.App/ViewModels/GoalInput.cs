using UnderMyDesk.Core.Stats;
using UnderMyDesk.Core.Text;

namespace UnderMyDesk.App.ViewModels;

/// <summary>The daily goal box in Settings and on the welcome screen.</summary>
public static class GoalInput
{
    /// <summary>The line under the box: the allowed range, or what to fix.</summary>
    public static string Hint(bool valid) => valid
        ? $"From {Fmt.Steps(StepGoal.Min)} to {Fmt.Steps(StepGoal.Max)} steps."
        : $"Enter a number from {Fmt.Steps(StepGoal.Min)} to {Fmt.Steps(StepGoal.Max)}.";
}

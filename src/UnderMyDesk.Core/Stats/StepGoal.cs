using System.Globalization;

namespace UnderMyDesk.Core.Stats;

/// <summary>The daily step goal the user can set.</summary>
public static class StepGoal
{
    public const int Min = 1000;
    public const int Max = 50000;

    // Group separators taken in any culture: comma (en-US), U+2019 and apostrophe (de-CH). The culture adds its own,
    // such as the dot of de-DE. The no-break spaces of fr-CH count as white space.
    const string GroupSeparators = ",’'";

    public static bool IsValid(int goal) => goal is >= Min and <= Max;

    /// <inheritdoc cref="TryParse(string, IFormatProvider?, out int)"/>
    public static bool TryParse(string text, out int goal) => TryParse(text, null, out goal);

    /// <summary>
    /// Reads a goal as typed, with or without group separators, those of <paramref name="culture"/> (the current
    /// culture when null) included. False when it is outside the range.
    /// </summary>
    public static bool TryParse(string text, IFormatProvider? culture, out int goal)
    {
        var separators = GroupSeparators + NumberFormatInfo.GetInstance(culture).NumberGroupSeparator;
        var digits = string.Concat(text.Where(c => !separators.Contains(c) && !char.IsWhiteSpace(c)));
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out goal) && IsValid(goal);
    }
}

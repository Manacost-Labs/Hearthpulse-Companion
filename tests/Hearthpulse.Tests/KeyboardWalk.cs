using System.Globalization;

namespace Hearthpulse.Tests;

/// <summary>
/// One place Tab stops at, as the player meets it: what it is, what a screen reader says, where it stands in its window
/// and whether it shows the focus. Built by the walk of each UI, checked by <see cref="KeyboardWalk"/>.
/// </summary>
internal sealed record TabStop(string Kind, string Name, double Left, double Top, double Right, double Bottom, bool Ring, string Place)
{
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{Kind} \"{Name}\" [{Left:0},{Top:0} {Right - Left:0}x{Bottom - Top:0}]{(Ring ? string.Empty : " NO RING")} in {Place}");
}

/// <summary>What the keyboard walks of both UIs hold the Tab order to (skill better-accessibility, WCAG 2.4.3, 2.4.7, 4.1.2).</summary>
internal static class KeyboardWalk
{
    /// <summary>The findings of a walk, empty when every stop is named, shows its focus and follows the one before it as read.</summary>
    public static List<string> Problems(IReadOnlyList<TabStop> stops)
    {
        var problems = new List<string>();
        for (var i = 0; i < stops.Count; i++)
        {
            var stop = stops[i];
            if (!Usable(stop.Name))
            {
                problems.Add($"no name: {stop}");
            }

            if (!stop.Ring)
            {
                problems.Add($"no visible focus: {stop}");
            }

            if (stop.Right - stop.Left < 1 || stop.Bottom - stop.Top < 1)
            {
                problems.Add($"nothing to see: {stop}");
            }

            if (i > 0 && Backwards(stops[i - 1], stop))
            {
                problems.Add($"out of order: {stop} after {stops[i - 1]}");
            }
        }

        return problems;
    }

    /// <summary>
    /// Whether <paramref name="next"/> stands before <paramref name="stop"/> as read: left of it on the same line, or over
    /// it. The top of the next column, right of all of <paramref name="stop"/>, is read after it.
    /// </summary>
    private static bool Backwards(TabStop stop, TabStop next)
    {
        const double slack = 2;
        var sameLine = next.Top < stop.Bottom - slack && next.Bottom > stop.Top + slack;
        return sameLine ? next.Right <= stop.Left + slack : next.Bottom <= stop.Top + slack && next.Left < stop.Right - slack;
    }

    /// <summary>What a person would say: not empty, not an icon, not a type name, not a record's printout.</summary>
    public static bool Usable(string name) => name.Trim().Length > 0
        && !name.StartsWith("Avalonia.", StringComparison.Ordinal) && !name.StartsWith("Hearthpulse.", StringComparison.Ordinal)
        && !name.Contains(" { ", StringComparison.Ordinal)
        && name.Any(c => !char.IsSurrogate(c) && !char.IsWhiteSpace(c) && c is not (>= '\uE000' and <= '\uF8FF'));
}

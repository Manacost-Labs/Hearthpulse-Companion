#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Behaviors;
#else
namespace Hearthpulse.UI.Behaviors;
#endif

/// <summary>What the arrows do in a group of radio buttons.</summary>
public enum RadioArrows
{
    /// <summary>Not a group this behavior looks after.</summary>
    None,

    /// <summary>An arrow picks the next choice (segments, tabs): what it opens is on the same page.</summary>
    Pick,

    /// <summary>An arrow only moves the focus, Enter or Space picks (page lists): walking the list opens nothing on the way.</summary>
    Walk,
}

/// <summary>
/// The one Tab stop of a radio group (WAI-ARIA radio group): Tab enters it at the choice made, the arrows move inside.
/// Each UI's <c>RadioKeys</c> finds the group and maps the keys.
/// </summary>
public static class RadioStops
{
    /// <summary>All four arrows, Home and End, stopping at the ends.</summary>
    public static ListNavigationOptions Keys { get; } = new() { Orientation = NavOrientation.Both };

    /// <summary>
    /// The button Tab stops at: the one with the focus (so Tab from it leaves the group), else the chosen one, else the
    /// first; only among those that can take the focus. -1 when none can.
    /// </summary>
    public static int StopOf(int count, Func<int, bool> usable, Func<int, bool> focused, Func<int, bool> chosen)
    {
        ArgumentNullException.ThrowIfNull(usable);
        ArgumentNullException.ThrowIfNull(focused);
        ArgumentNullException.ThrowIfNull(chosen);
        var candidates = Enumerable.Range(0, count).Where(usable).ToList();
        foreach (var rule in new[] { focused, chosen, _ => true })
        {
            if (candidates.FindIndex(i => rule(i)) is var at and >= 0)
            {
                return candidates[at];
            }
        }

        return -1;
    }
}

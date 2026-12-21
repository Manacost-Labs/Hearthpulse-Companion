#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Infrastructure;
#else
namespace Hearthpulse.UI.Infrastructure;
#endif

/// <summary>
/// Path data of the sidebar's line icons (Graphite, owner's round 10: the pages have the game's own mode icons,
/// Assets/Nav, see NavIcons): Settings and the foot's Overlay and Feedback, from the Tabler Icons outline set
/// (https://tabler.io/icons, MIT, notice in THIRD-PARTY-NOTICES.txt), in Tabler's 24 x 24 box, drawn as a stroke (no
/// fill) with round caps and joins, 20 px wide with a 1.75 px stroke, muted, the open page's in the accent.
/// </summary>
public static class NavIconData
{
    /// <summary>The icons' box: Tabler draws in 24 x 24.</summary>
    public const double Box = 24;

    /// <summary>Settings: Tabler "settings" (https://tabler.io/icons/icon/settings).</summary>
    public const string Settings = "M10.325 4.317c.426 -1.756 2.924 -1.756 3.35 0a1.724 1.724 0 0 0 2.573 1.066c1.543 -.94 3.31 .826 2.37 2.37a1.724 1.724 0 0 0 1.065 2.572c1.756 .426 1.756 2.924 0 3.35a1.724 1.724 0 0 0 -1.066 2.573c.94 1.543 -.826 3.31 -2.37 2.37a1.724 1.724 0 0 0 -2.572 1.065c-.426 1.756 -2.924 1.756 -3.35 0a1.724 1.724 0 0 0 -2.573 -1.066c-1.543 .94 -3.31 -.826 -2.37 -2.37a1.724 1.724 0 0 0 -1.065 -2.572c-1.756 -.426 -1.756 -2.924 0 -3.35a1.724 1.724 0 0 0 1.066 -2.573c-.94 -1.543 .826 -3.31 2.37 -2.37c1 .608 2.296 .07 2.572 -1.065 M9 12a3 3 0 1 0 6 0a3 3 0 0 0 -6 0";

    /// <summary>The overlay, a panel over the game's screen: Tabler "picture-in-picture" (https://tabler.io/icons/icon/picture-in-picture).</summary>
    public const string Overlay = "M11 19h-6a2 2 0 0 1 -2 -2v-10a2 2 0 0 1 2 -2h14a2 2 0 0 1 2 2v4 M14 15a1 1 0 0 1 1 -1h5a1 1 0 0 1 1 1v3a1 1 0 0 1 -1 1h-5a1 1 0 0 1 -1 -1l0 -3";

    /// <summary>Feedback: Tabler "message" (https://tabler.io/icons/icon/message).</summary>
    public const string Feedback = "M8 9h8 M8 13h6 M18 4a3 3 0 0 1 3 3v8a3 3 0 0 1 -3 3h-5l-5 3v-3h-2a3 3 0 0 1 -3 -3v-8a3 3 0 0 1 3 -3h12";
}

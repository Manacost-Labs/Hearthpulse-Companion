#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Infrastructure;
#else
namespace Hearthpulse.UI.Infrastructure;
#endif

/// <summary>
/// Path data of the sidebar's line icons (Graphite): Tabler Icons outline set (https://tabler.io/icons, MIT, notice in
/// THIRD-PARTY-NOTICES.txt), in Tabler's 24 x 24 box, drawn as strokes (no fill) with round caps and joins. Each UI's
/// <c>NavIcons</c> parses them; the nav item draws them 20 px wide with a 1.75 px stroke, muted, the open page's in the
/// accent.
/// </summary>
public static class NavIconData
{
    /// <summary>The icons' box: Tabler draws in 24 x 24.</summary>
    public const double Box = 24;

    /// <summary>Home: Tabler "home" (https://tabler.io/icons/icon/home).</summary>
    public const string Home = "M5 12l-2 0l9 -9l9 9l-2 0 M5 12v7a2 2 0 0 0 2 2h10a2 2 0 0 0 2 -2v-7 M9 21v-6a2 2 0 0 1 2 -2h2a2 2 0 0 1 2 2v6";

    /// <summary>Battlegrounds: the tavern's mug: Tabler "beer" (https://tabler.io/icons/icon/beer).</summary>
    public const string Battlegrounds = "M9 21h6a1 1 0 0 0 1 -1v-3.625c0 -1.397 .29 -2.775 .845 -4.025l.31 -.7c.556 -1.25 .845 -2.253 .845 -3.65v-4a1 1 0 0 0 -1 -1h-10a1 1 0 0 0 -1 1v4c0 1.397 .29 2.4 .845 3.65l.31 .7a9.931 9.931 0 0 1 .845 4.025v3.625a1 1 0 0 0 1 1 M6 8h12";

    /// <summary>Standard: Tabler "cards" (https://tabler.io/icons/icon/cards).</summary>
    public const string Standard = "M3.604 7.197l7.138 -3.109a.96 .96 0 0 1 1.27 .527l4.924 11.902a1 1 0 0 1 -.514 1.304l-7.137 3.109a.96 .96 0 0 1 -1.271 -.527l-4.924 -11.903a1 1 0 0 1 .514 -1.304l0 .001 M15 4h1a1 1 0 0 1 1 1v3.5 M20 6c.264 .112 .52 .217 .768 .315a1 1 0 0 1 .53 1.311l-2.298 5.374";

    /// <summary>Wild: Tabler "leaf" (https://tabler.io/icons/icon/leaf).</summary>
    public const string Wild = "M5 21c.5 -4.5 2.5 -8 7 -10 M9 18c6.218 0 10.5 -3.288 11 -12v-2h-4.014c-9 0 -11.986 4 -12 9c0 1 0 3 2 5h3l.014 0";

    /// <summary>Arena: Tabler "swords" (https://tabler.io/icons/icon/swords).</summary>
    public const string Arena = "M21 3v5l-11 9l-4 4l-3 -3l4 -4l9 -11l5 0 M5 13l6 6 M14.32 17.32l3.68 3.68l3 -3l-3.365 -3.365 M10 5.5l-2 -2.5h-5v5l3 2.5";

    /// <summary>Tavern Brawl: a fist: Tabler "hand-grab" (https://tabler.io/icons/icon/hand-grab).</summary>
    public const string Brawl = "M8 11v-3.5a1.5 1.5 0 0 1 3 0v2.5 M11 9.5v-3a1.5 1.5 0 0 1 3 0v3.5 M14 7.5a1.5 1.5 0 0 1 3 0v2.5 M17 9.5a1.5 1.5 0 0 1 3 0v4.5a6 6 0 0 1 -6 6h-2h.208a6 6 0 0 1 -5.012 -2.7l-.196 -.3c-.312 -.479 -1.407 -2.388 -3.286 -5.728a1.5 1.5 0 0 1 .536 -2.022a1.867 1.867 0 0 1 2.28 .28l1.47 1.47";

    /// <summary>History: Tabler "history" (https://tabler.io/icons/icon/history).</summary>
    public const string History = "M12 8l0 4l2 2 M3.05 11a9 9 0 1 1 .5 4m-.5 5v-5h5";

    /// <summary>Collection: Tabler "books" (https://tabler.io/icons/icon/books).</summary>
    public const string Collection = "M5 5a1 1 0 0 1 1 -1h2a1 1 0 0 1 1 1v14a1 1 0 0 1 -1 1h-2a1 1 0 0 1 -1 -1l0 -14 M9 5a1 1 0 0 1 1 -1h2a1 1 0 0 1 1 1v14a1 1 0 0 1 -1 1h-2a1 1 0 0 1 -1 -1l0 -14 M5 8h4 M9 16h4 M13.803 4.56l2.184 -.53c.562 -.135 1.133 .19 1.282 .732l3.695 13.418a1.02 1.02 0 0 1 -.634 1.219l-.133 .041l-2.184 .53c-.562 .135 -1.133 -.19 -1.282 -.732l-3.695 -13.418a1.02 1.02 0 0 1 .634 -1.219l.133 -.041 M14 9l4 -1 M16 16l3.923 -.98";

    /// <summary>Achievements: Tabler "trophy" (https://tabler.io/icons/icon/trophy).</summary>
    public const string Achievements = "M8 21l8 0 M12 17l0 4 M7 4l10 0 M17 4v8a5 5 0 0 1 -10 0v-8 M3 9a2 2 0 1 0 4 0a2 2 0 1 0 -4 0 M17 9a2 2 0 1 0 4 0a2 2 0 1 0 -4 0";

    /// <summary>Recap: Tabler "gift" (https://tabler.io/icons/icon/gift).</summary>
    public const string Wrapped = "M3 9a1 1 0 0 1 1 -1h16a1 1 0 0 1 1 1v2a1 1 0 0 1 -1 1h-16a1 1 0 0 1 -1 -1l0 -2 M12 8l0 13 M19 12v7a2 2 0 0 1 -2 2h-10a2 2 0 0 1 -2 -2v-7 M7.5 8a2.5 2.5 0 0 1 0 -5a4.8 8 0 0 1 4.5 5a4.8 8 0 0 1 4.5 -5a2.5 2.5 0 0 1 0 5";

    /// <summary>Settings: Tabler "settings" (https://tabler.io/icons/icon/settings).</summary>
    public const string Settings = "M10.325 4.317c.426 -1.756 2.924 -1.756 3.35 0a1.724 1.724 0 0 0 2.573 1.066c1.543 -.94 3.31 .826 2.37 2.37a1.724 1.724 0 0 0 1.065 2.572c1.756 .426 1.756 2.924 0 3.35a1.724 1.724 0 0 0 -1.066 2.573c.94 1.543 -.826 3.31 -2.37 2.37a1.724 1.724 0 0 0 -2.572 1.065c-.426 1.756 -2.924 1.756 -3.35 0a1.724 1.724 0 0 0 -2.573 -1.066c-1.543 .94 -3.31 -.826 -2.37 -2.37a1.724 1.724 0 0 0 -1.065 -2.572c-1.756 -.426 -1.756 -2.924 0 -3.35a1.724 1.724 0 0 0 1.066 -2.573c-.94 -1.543 .826 -3.31 2.37 -2.37c1 .608 2.296 .07 2.572 -1.065 M9 12a3 3 0 1 0 6 0a3 3 0 0 0 -6 0";
}

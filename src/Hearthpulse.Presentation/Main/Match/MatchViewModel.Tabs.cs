#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>Which tabs of the match page show, which is open, and why one has nothing to show.</summary>
public sealed partial class MatchViewModel
{
    public bool ShowBgTabs => _page is { IsBattlegrounds: true };

    public string? TabTip => _page?.Missing;

    public string? BgReplayTip => TabTip ?? (HasBattlegroundsSteps ? null : Loc.T("Match.Player.BgOldFile"));

    // The tab and side radios bind two-way: a radio being unchecked by its group sets false, which is ignored.
    /// <summary>The Replay tab is open: the player bar and the table of either mode.</summary>
    public bool ShowReplay { get => HasPlayer && Tab == "Replay"; set => Pick(value, "Replay"); }

    public bool ShowConstructedTable => IsConstructed && Tab == "Replay";

    public bool ShowBattlegroundsTable => HasBattlegroundsSteps && Tab == "Replay";

    public bool ShowDecks { get => IsConstructed && Tab == "Decks"; set => Pick(value, "Decks"); }

    public bool ShowAnalysis { get => IsConstructed && Tab == "Analysis"; set => Pick(value, "Analysis"); }

    public bool ShowRounds { get => IsBattlegrounds && Tab != "Lobby" && !ShowBattlegroundsTable; set => Pick(value, "Rounds"); }

    public bool ShowLobby { get => IsBattlegrounds && Tab == "Lobby"; set => Pick(value, "Lobby"); }
}

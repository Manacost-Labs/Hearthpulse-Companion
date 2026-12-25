#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main.Home;
#endif
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>The head of the match page: the place or the result, the game and its facts, the 3D button; the table of a game without steps.</summary>
public sealed partial class MatchViewModel
{
    private HomeStage? _stage;
    private RelayCommand? _watch3D;
    private RelayCommand? _backToTable;

    /// <summary>The game as Home's stage shows it: its place ("2nd") or result, its final board or the cards played.</summary>
    public HomeStage? Stage { get => _stage; private set => Set(ref _stage, value); }

    /// <summary>"Battlegrounds, 20 Dec 2026, 18:34, 15 turns, 30 min".</summary>
    public string StageCaption => Header is { } header && _page is { } page
        ? string.Join(", ", new[] { header.Subtitle.Replace(" · ", ", ", StringComparison.Ordinal), page.Game.Turns > 0 ? Loc.P("Main.Game.Turns", page.Game.Turns) : string.Empty }
            .Concat(GameWords.LengthOf(page.Game)).Where(s => s.Length > 0))
        : string.Empty;

    /// <summary>What tells this game from another: the opponent and the ranks, the Coin, the decks; the tavern tier and the rating.</summary>
    public string StageDetails => Header is not { } header || _page is not { } page ? string.Empty
        : string.Join(" · ", (page.IsBattlegrounds ? BattlegroundsDetails(header) : ConstructedDetails(header)).Where(s => s.Length > 0));

    /// <summary>A game without steps and rounds still has its table: the final board or the cards played.</summary>
    public bool ShowStageTable => _page?.Missing is not null && Stage is { Table: { HasMinions: true } or { HasCards: true } };

    /// <summary>The 3D board is not on screen and the game has one.</summary>
    public bool ShowWatch3D => ShowReplay3D && !ShowBackToTable;

    public bool ShowBackToTable => Replay3DInline && ShowReplay;

    /// <summary>The line over the replay: the board's turns and buttons, or that it is on its way or cannot load.</summary>
    public bool Show3DRow => ShowInline3D || Replay3DPending || Replay3DOffline;

    /// <summary>The Replay tab with the 3D board, at the table's step.</summary>
    public RelayCommand Watch3D => _watch3D ??= new RelayCommand(() =>
    {
        Tab = "Replay";
        Replay3DInline = true;
    });

    public RelayCommand BackToTable => _backToTable ??= new RelayCommand(() => Replay3DInline = false);

    private HomeStage StageOf(MatchPage page) => HomeGames.StageOf(page.Game, _owner.CardData, today: null);

    private static IEnumerable<string> BattlegroundsDetails(MatchHeader header) =>
        header.Facts.Skip(2).Select(FactText).Prepend(header.Local.Rank);

    private static IEnumerable<string> ConstructedDetails(MatchHeader header)
    {
        yield return Named(Loc.T("Match.You"), header.Local.Rank);
        yield return Named(header.Opponent.Name, header.Opponent.Rank);
        // The length and the turns are in the caption.
        foreach (var fact in header.Facts.Skip(2))
        {
            yield return fact.Label == Loc.T("Match.Fact.Coin") ? fact.Value : FactText(fact);
        }

        static string Named(string name, string rank) => rank.Length > 0 ? $"{name}: {rank}" : name == Loc.T("Match.You") ? string.Empty : name;
    }

    private static string FactText(MatchFact fact) => $"{fact.Label}: {fact.Value}";

    private void RaiseStage()
    {
        Raise(nameof(StageCaption));
        Raise(nameof(StageDetails));
        Raise(nameof(ShowStageTable));
        RaiseWatch3D();
    }

    private void RaiseWatch3D()
    {
        Raise(nameof(ShowWatch3D));
        Raise(nameof(ShowBackToTable));
        Raise(nameof(Show3DRow));
    }
}

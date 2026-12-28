#if HEARTHPULSE_WPF
using Hearthpulse.App.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;
using Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Overlay;
#endif
using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// A minion of the final board in the rating chart's hover card: drawn by <c>MinionToken</c> via <see cref="Face"/>,
/// with the name and full numbers in <see cref="Tip"/>.
/// </summary>
public sealed record BoardMinionRow(string CardId, string Name, int Attack, int Health, bool Golden) : IImmutableView
{
    /// <summary>Numbers from here on are shortened to thousands, so a badge stays as wide as its column.</summary>
    public const int ShortFrom = 10_000;

    /// <summary>The minion as the game's token draws it (frame, portrait, stats and printed Deathrattle).</summary>
    public MinionFace Face { get; init; } = new(CardId, Attack, Health, Golden);

    public string AttackText => Stat(Attack);

    public string HealthText => Stat(Health);

    /// <summary>The minion's name with its attack and health in full ("Name: 12 500 attack, 9 800 health").</summary>
    public string Tip => string.Join(" · ", new[] { Loc.F("Stats.Bg.MinionTip", Name, Attack.ToString("N0", Loc.DateCulture), Health.ToString("N0", Loc.DateCulture)) }
        .Concat(Face.Decorations()));

    /// <summary>
    /// A stat as the badge shows it: whole and without group separators up to 9 999 ("1240"), from
    /// <see cref="ShortFrom"/> in thousands with one decimal ("12,5к" in Russian, "12.5k" in English, "12к" with no zero
    /// decimal), from 100 000 in whole thousands ("125к"): at most five signs, which fit half a 64-unit column.
    /// </summary>
    public static string Stat(int value)
    {
        if (value > -ShortFrom && value < ShortFrom)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }

        var thousands = value / 1000.0;
        var shown = Math.Abs(thousands) < 100
            ? Math.Round(thousands, 1, MidpointRounding.AwayFromZero).ToString("0.#", Loc.DateCulture)
            : Math.Round(thousands, MidpointRounding.AwayFromZero).ToString("0", Loc.DateCulture);
        return Loc.F("Stats.Bg.Thousands", shown);
    }
}

/// <summary>Materialize the minions only when the chart opens this game's hover card.</summary>
internal sealed class BgHoverBoard : IReadOnlyList<BoardMinionRow>
{
    public static IReadOnlyList<BoardMinionRow> Of(GameRecord game, CardDb cards) =>
        BattlegroundsStats.BoardSize(game) is > 0 and var count ? new BgHoverBoard(game, cards, count) : [];

    private readonly Lazy<IReadOnlyList<BoardMinionRow>> _rows;

    private BgHoverBoard(GameRecord game, CardDb cards, int count)
    {
        Count = count;
        _rows = new(() => BattlegroundsStats.FinalBoard(game)
            .Select(m => new BoardMinionRow(m.CardId, cards.NameOf(m.CardId), m.Attack, m.Health, m.Golden)
            {
                Face = MinionFaces.Build(cards, m.CardId, m.Attack, m.Health, m.Golden, m.Marks),
            }).ToArray());
    }

    public int Count { get; }
    public BoardMinionRow this[int index] => _rows.Value[index];
    public IEnumerator<BoardMinionRow> GetEnumerator() => _rows.Value.GetEnumerator();
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>A Battlegrounds game on the rating chart, with what its hover card shows.</summary>
public sealed record BgGamePoint(
    double ChartValue,
    string ChartLabel,
    string HeroCardId,
    string HeroName,
    string Place,
    string PlaceKey,
    string Delta,
    int DeltaValue,
    string When,
    IReadOnlyList<BoardMinionRow> Board) : IImmutableView, IChartValue;

/// <summary>A ranked game on the rank chart, with what its hover card shows (<see cref="Result"/> is the saved "Win"/"Loss" for its colour).</summary>
public sealed record CtGamePoint(
    double ChartValue,
    string ChartLabel,
    string HeroCardId,
    string Title,
    string Result,
    string ResultText,
    string Detail,
    string When) : IImmutableView, IChartValue;

/// <summary>One hero in "Hero performance": your numbers, the community's (when known) and the difference.</summary>
public sealed record BgHeroPerfRow(
    string CardId,
    string Name,
    string Games,
    string Net,
    int NetValue,
    IReadOnlyList<double?> CombatYou,
    IReadOnlyList<double?>? CombatGlobal,
    IReadOnlyList<double> PlacesYou,
    IReadOnlyList<double>? PlacesGlobal,
    string AveragePlace,
    double AverageFraction,
    VsGlobal AverageVs,
    string PickRate,
    double PickFraction,
    VsGlobal PickVs) : IImmutableView
{
    /// <summary>A rating was read for some of the hero's games.</summary>
    public bool HasNet { get; init; }
}

/// <summary>
/// A "vs Global" difference: the text (e.g. "0.42"), an arrow for its direction and whether it is good for the
/// player (+1), bad (-1) or neutral (0). <see cref="Shown"/> is false when there is no community number.
/// </summary>
public sealed record VsGlobal(bool Shown, string Text, string Glyph, int Sign) : IImmutableView
{
    public static VsGlobal None { get; } = new(false, string.Empty, string.Empty, 0);

    /// <summary>
    /// Difference of <paramref name="mine"/> to <paramref name="global"/>; <paramref name="lowerIsBetter"/> for placements.
    /// Rates (<paramref name="percent"/>) are written in the culture's percent pattern, like every other percentage.
    /// </summary>
    public static VsGlobal Of(double? mine, double? global, bool lowerIsBetter, string format, bool percent = false)
    {
        if (mine is not { } m || global is not { } g)
        {
            return None;
        }

        var diff = m - g;
        var rounded = percent ? Math.Round(diff * 100) : Math.Round(diff, format == "0.00" ? 2 : 0);
        var sign = rounded == 0 ? 0 : (rounded < 0) == lowerIsBetter ? 1 : -1;
        var glyph = rounded > 0 ? "\U000F0360" : rounded < 0 ? "\U000F035D" : "\U000F0374";
        var text = percent ? (Math.Abs(rounded) / 100).ToString("P0", CultureInfo.CurrentCulture) : Math.Abs(diff).ToString(format, CultureInfo.CurrentCulture);
        return new VsGlobal(true, text, glyph, sign);
    }
}

/// <summary>A group in a My Stats table (class, opponent class, archetype, game length).</summary>
public sealed record StatGroupRow(string Label, string CardId, string Games, string Record, string WinRate, double WinFraction, VsGlobal Vs, int GameCount = 0) : IImmutableView
{
    /// <summary>The win rate's colour: +1 from 53 %, -1 up to 47 %, 0 between them, when there is no rate and with too few games.</summary>
    public int WinSign => WinRate == "—" || Few ? 0 : MetaTiers.WinRateSign(WinFraction);

    /// <summary>Too few games to tell (when the count is known): the win rate is dimmed, with the reason in its tip.</summary>
    public bool Few => GameCount > 0 && GameCount < DeckDetails.SmallSample;

    public string WinTip => Few ? DeckVersionsText.FewGamesTip : Loc.T("Stats.Table.WinRate");

    /// <summary>The win rate's colour key (<see cref="DisplayRules.WinKey"/>): Win, Loss, Even, or Few (dimmed).</summary>
    public string WinKey => Few ? "Few" : WinSign switch { > 0 => "Win", < 0 => "Loss", _ => "Even" };

    /// <summary>+1 on the table's best win rate, -1 on its worst (groups with enough games only), else 0.</summary>
    public int WinMark { get; init; }

    public bool WinBest => WinMark > 0;

    public bool WinWorst => WinMark < 0;

    /// <summary>The value of a sortable column: "Name", "Games" or "WinRate".</summary>
    internal IComparable? SortValue(string column) => column switch
    {
        "Name" => Label,
        "Games" => GameCount,
        _ => WinRate == "—" ? null : WinFraction,
    };

    /// <summary>The rows with the best and the worst win rate flagged (groups of <see cref="DeckDetails.SmallSample"/> games or more).</summary>
    internal static List<StatGroupRow> Marked(IReadOnlyList<StatGroupRow> rows)
    {
        var marks = TableSort.BestAndWorst(rows, r => r.SortValue("WinRate") as double?, r => r.GameCount >= DeckDetails.SmallSample);
        return rows.Select((r, i) => r with { WinMark = marks[i] }).ToList();
    }
}

/// <summary>
/// A final place in "Where you finish": "1st", its share of the games, the bar against the most common place and
/// whether it counts as a top finish (top 4, top 2 in Duos) for the bar's colour.
/// </summary>
public sealed record BgPlaceRow(string Place, string Share, double Fraction, bool Top, string Tip) : IImmutableView
{
    public int Count { get; init; }

    /// <summary>The games of the most common place: what the lanes' lengths are measured against.</summary>
    public int Most { get; init; }

    /// <summary>The latest games that ended here, newest first (at most <see cref="BgPlaceGame.Kept"/>).</summary>
    public IReadOnlyList<BgPlaceGame> Games { get; init; } = [];

    /// <summary>No game ended on this place: the row keeps its empty track and shows "—" instead of "0 %".</summary>
    public bool Empty => Fraction <= 0;
}

/// <summary>One Arena run.</summary>
/// <param name="DeckAverage">"41" (ArenaSmith average of the run's deck), or empty.</param>
public sealed record ArenaRunRow(string ClassName, string HeroCardId, string Record, int Wins, string When, string Status, bool Finished, string DeckAverage = "", string DeckTier = "") : IImmutableView
{
    /// <summary>"Deck score: 41"; empty without a scored deck.</summary>
    public string DeckScore => DeckAverage.Length > 0 ? Loc.F("Arena.Page.RunDeck", DeckAverage) : string.Empty;

    /// <summary>"28 October 00:33, 10 games".</summary>
    public string Caption => $"{When}, {Status}";

    /// <summary>The cards the run's deck is known by, or that its deck was not saved.</summary>
    public HomeTable Table { get; init; } = HomeTable.Empty;

    public string CardsTitle => Loc.F("Main.Home.Deck.Spoken", $"{ClassName}, {Record}");

    /// <summary>The run's key (<see cref="ArenaRun.Key"/>): its rewards are kept under it.</summary>
    public string Key { get; init; } = string.Empty;

    /// <summary>The rewards the player entered, or null.</summary>
    public Core.Arena.ArenaRewards? Rewards { get; init; }

    /// <summary>The chip's rewards above 0; empty shows "Add rewards".</summary>
    public IReadOnlyList<ArenaRewardPart> RewardParts { get; init; } = [];

    public bool HasRewards => RewardParts.Count > 0;

    /// <summary>The chip's tooltip and screen-reader name.</summary>
    public string RewardsTip { get; init; } = string.Empty;

    /// <summary>Opens this run's rewards editor (the page's command, the key as its parameter).</summary>
    public RelayCommand? EditRewards { get; init; }

    /// <summary>The open rewards editor when it is this run's, else null.</summary>
    public ArenaRewardsEdit? Edit { get; init; }

    public bool Editing => Edit is not null;

    /// <summary>A run that reached the most wins (12): its record is drawn in gold with the trophy.</summary>
    public bool Perfect => Wins >= ArenaStats.MaxWins;

    /// <summary>
    /// The record's colour key for the KeyBrush converter (display only), by its wins: 7 or more "LEGENDARY" (gold),
    /// 3 to 6 "Even" (plain text), 2 or fewer muted.
    /// </summary>
    public string ResultKey => Wins switch { >= 7 => "LEGENDARY", >= 3 => "Even", _ => "Few" };
}

public sealed partial class MainViewModel
{
    private IReadOnlyList<GameRecord> _allGames = [];
    private StatsPeriod _bgPeriod = StatsPeriod.All;
    private BgHeroSort _bgSort = BgHeroSort.Games;
    private int _bgMinGames = 1;
    private BgOverview _bgOverview = BgOverview.None;
    private IReadOnlyList<BgPlaceRow> _bgPlaces = [];
    private IReadOnlyList<IChartValue> _bgRatingChart = [];
    private IReadOnlyList<BgHeroPerfRow> _bgHeroPerf = [];
    private string _bgStatsNote = string.Empty;
    private string _bgSimAccuracy = string.Empty;
    private string _bgSimAccuracyTip = string.Empty;

    private string _ctFormat = "FT_STANDARD";
    private StatsPeriod _ctPeriod = StatsPeriod.All;
    private CtOverview _ctOverview = CtOverview.None;
    private bool _bgHeroAllColumns;
    private IReadOnlyList<IChartValue> _ctRankChart = [];
    private IReadOnlyList<StatGroupRow> _ctClasses = [];
    private IReadOnlyList<StatGroupRow> _ctOpponents = [];
    private IReadOnlyList<StatGroupRow> _ctArchetypes = [];
    private IReadOnlyList<StatGroupRow> _ctLengths = [];
    private string _ctStatsNote = string.Empty;

    private StatsPeriod _arenaPeriod = StatsPeriod.All;
    private IReadOnlyList<StatGroupRow> _arenaClasses = [];
    private IReadOnlyList<StatGroupRow> _arenaOpponents = [];

    private RelayCommand? _setBgPeriod;
    private RelayCommand? _setBgSort;
    private RelayCommand? _setBgMinGames;
    private RelayCommand? _setCtPeriod;
    private RelayCommand? _setArenaPeriod;
    private TableSort? _ctClassesSort;
    private TableSort? _ctOpponentsSort;
    private TableSort? _ctArchetypesSort;
    private TableSort? _arenaClassesSort;
    private TableSort? _arenaOpponentsSort;

    public RelayCommand SetBgPeriod => _setBgPeriod ??= new RelayCommand(p => { _bgPeriod = ParsePeriod(p); RebuildBattlegroundsStats(); });

    public RelayCommand SetBgSort => _setBgSort ??= new RelayCommand(p =>
    {
        _bgSort = Enum.TryParse<BgHeroSort>(p as string, out var sort) ? sort : BgHeroSort.Games;
        RebuildBattlegroundsStats();
    });

    public RelayCommand SetBgMinGames => _setBgMinGames ??= new RelayCommand(p =>
    {
        _bgMinGames = Math.Max(1, Convert.ToInt32(p, CultureInfo.InvariantCulture));
        RebuildBattlegroundsStats();
    });

    /// <summary>The FormatType the Standard or Wild page shows: "FT_STANDARD" or "FT_WILD".</summary>
    public string ConstructedFormat => _ctFormat;

    /// <summary>
    /// Shows the Constructed page for one FormatType (the Standard and Wild nav items). My stats and your decks follow
    /// it. An open deck of the other format closes.
    /// </summary>
    public void ShowConstructedFormat(string formatType)
    {
        if (formatType != _ctFormat)
        {
            _ctFormat = formatType;
            if (DeckOpen && _deckFamilies.FirstOrDefault(f => f.Key == _openDeckKey) is { } open
                && ConstructedPage.FormatOf(ConstructedPage.PageOf(open.Format)) != formatType)
            {
                CloseDeck();
            }

            Raise(nameof(ConstructedFormat));
            RebuildConstructedPage();
            // An open card stays open and shows the other format's numbers.
            RebuildCard(fresh: true);
        }

        // The deck, card and stats pages follow this format. The overlay keeps the game's.
        RequestPageMeta();
    }

    public RelayCommand SetCtPeriod => _setCtPeriod ??= new RelayCommand(p => SetCtPeriodTo(ParsePeriod(p)));

    /// <summary>
    /// The Standard / Wild period's segments, checked from the model: the choice stays while the app runs, through a page
    /// rebuilt by the window, a format switch or a theme change (a segment only sets it; unchecking is the group's doing).
    /// </summary>
    public bool CtPeriodAll { get => _ctPeriod == StatsPeriod.All; set => CheckCtPeriod(StatsPeriod.All, value); }

    /// <inheritdoc cref="CtPeriodAll"/>
    public bool CtPeriodWeek { get => _ctPeriod == StatsPeriod.Week; set => CheckCtPeriod(StatsPeriod.Week, value); }

    /// <inheritdoc cref="CtPeriodAll"/>
    public bool CtPeriodMonth { get => _ctPeriod == StatsPeriod.Month; set => CheckCtPeriod(StatsPeriod.Month, value); }

    /// <inheritdoc cref="CtPeriodAll"/>
    public bool CtPeriodSeason { get => _ctPeriod == StatsPeriod.Season; set => CheckCtPeriod(StatsPeriod.Season, value); }

    private void CheckCtPeriod(StatsPeriod period, bool value)
    {
        if (value)
        {
            SetCtPeriodTo(period);
        }
    }

    private void SetCtPeriodTo(StatsPeriod period)
    {
        if (period == _ctPeriod)
        {
            return;
        }

        _ctPeriod = period;
        foreach (var name in new[] { nameof(CtPeriodAll), nameof(CtPeriodWeek), nameof(CtPeriodMonth), nameof(CtPeriodSeason) })
        {
            Raise(name);
        }

        RebuildConstructedPage();
    }

    private void RebuildConstructedPage()
    {
        RebuildConstructedStats();
        RebuildDecks();
    }

    private bool _ctMoreOpen;

    /// <summary>The «More» tiles of Standard / Wild are open: kept while the app runs, as the period is.</summary>
    public bool CtMoreOpen { get => _ctMoreOpen; set => Set(ref _ctMoreOpen, value); }

    public RelayCommand SetArenaPeriod => _setArenaPeriod ??= new RelayCommand(p => { _arenaPeriod = ParsePeriod(p); RebuildArenaStats(); });

    public BgOverview BgOverview { get => _bgOverview; private set => Set(ref _bgOverview, value); }

    /// <summary>Share of games per final place (index 0 = 1st) as one bar per place, empty without games.</summary>
    public IReadOnlyList<BgPlaceRow> BgPlaces { get => _bgPlaces; private set => Set(ref _bgPlaces, value); }

    public IReadOnlyList<IChartValue> BgRatingChart
    {
        get => _bgRatingChart;
        private set
        {
            if (Set(ref _bgRatingChart, value))
            {
                Raise(nameof(BgRatingShown));
                Raise(nameof(BgRatingOffShown));
                Raise(nameof(BgRatingLine));
                Raise(nameof(BgRatingNote));
            }
        }
    }

    /// <summary>
    /// The rating card shows beside where you finish: with a rated game in the period, or with the client not read
    /// (the card then keeps its one reason line, <see cref="RatingOffReason"/>). Otherwise (no rating read from the client
    /// yet) the places card takes the row (G-3).
    /// </summary>
    public bool BgRatingShown => _bgRatingChart.Count > 0 || ClientNotRead;

    /// <summary>«Результаты героев»: the combat win rate and pick rate columns; off by default.</summary>
    public bool BgHeroAllColumns { get => _bgHeroAllColumns; set => Set(ref _bgHeroAllColumns, value); }

    public IReadOnlyList<BgHeroPerfRow> BgHeroPerf { get => _bgHeroPerf; private set => Set(ref _bgHeroPerf, value); }

    public string BgStatsNote { get => _bgStatsNote; private set => Set(ref _bgStatsNote, value); }

    /// <summary>
    /// "Fight forecast right in 64% of fights, over 120 fights": the forecasts the overlay showed in the period's games
    /// against the results (<see cref="BattlegroundsStats.SimAccuracy"/>, local); empty without a forecast fight.
    /// </summary>
    public string BgSimAccuracy { get => _bgSimAccuracy; private set => Set(ref _bgSimAccuracy, value); }

    public string BgSimAccuracyTip { get => _bgSimAccuracyTip; private set => Set(ref _bgSimAccuracyTip, value); }

    /// <summary>The figures of Standard and Wild over the chosen period.</summary>
    public CtOverview CtOverview { get => _ctOverview; private set => Set(ref _ctOverview, value); }

    public IReadOnlyList<IChartValue> CtRankChart
    {
        get => _ctRankChart;
        private set
        {
            if (Set(ref _ctRankChart, value))
            {
                Raise(nameof(CtRankOffShown));
                Raise(nameof(CtRankLine));
                Raise(nameof(CtRankNote));
            }
        }
    }

    // The class and archetype tables sort by their column heads (most played first until one is clicked).
    public TableSort CtClassesSort => _ctClassesSort ??= GroupSort(() => CtClasses = CtClassesSort.Apply(CtClasses, (r, c) => r.SortValue(c)));

    public TableSort CtOpponentsSort => _ctOpponentsSort ??= GroupSort(() => CtOpponents = CtOpponentsSort.Apply(CtOpponents, (r, c) => r.SortValue(c)));

    public TableSort CtArchetypesSort => _ctArchetypesSort ??= GroupSort(() => CtArchetypes = CtArchetypesSort.Apply(CtArchetypes, (r, c) => r.SortValue(c)));

    public TableSort ArenaClassesSort => _arenaClassesSort ??= GroupSort(() => ArenaClasses = ArenaClassesSort.Apply(ArenaClasses, (r, c) => r.SortValue(c)));

    public TableSort ArenaOpponentsSort => _arenaOpponentsSort ??= GroupSort(() => ArenaOpponents = ArenaOpponentsSort.Apply(ArenaOpponents, (r, c) => r.SortValue(c)));

    private static TableSort GroupSort(Action changed) => new("Games", changed, "Name");

    public IReadOnlyList<StatGroupRow> CtClasses { get => _ctClasses; private set => Set(ref _ctClasses, value); }

    public IReadOnlyList<StatGroupRow> CtOpponents { get => _ctOpponents; private set => Set(ref _ctOpponents, value); }

    public IReadOnlyList<StatGroupRow> CtArchetypes { get => _ctArchetypes; private set => Set(ref _ctArchetypes, value); }

    public IReadOnlyList<StatGroupRow> CtLengths { get => _ctLengths; private set => Set(ref _ctLengths, value); }

    public string CtStatsNote { get => _ctStatsNote; private set => Set(ref _ctStatsNote, value); }

    public IReadOnlyList<StatGroupRow> ArenaClasses { get => _arenaClasses; private set => Set(ref _arenaClasses, value); }

    public IReadOnlyList<StatGroupRow> ArenaOpponents { get => _arenaOpponents; private set => Set(ref _arenaOpponents, value); }

    private enum StatsPage { Battlegrounds, Constructed, Arena, Brawl }

    // My Stats work happens off the UI thread; each page drops a result that a newer rebuild has overtaken.
    private readonly int[] _statsBuilds = new int[Enum.GetValues<StatsPage>().Length];
    private int _statsLoad;
    private volatile bool _statsStale = true;
    private bool _fullHistoryRequested;
    private IReadOnlyList<GameRecord>? _homeDeckGames;
    private string? _statsBgMode;
    private CardDb? _statsCards;

    // Live windows share one full history read, but only build pages the player has visited.
    // Off-screen renders need all the data before they create the window.
    internal bool DeferStatsUntilShown { get; init; }

    private readonly HashSet<StatsPage> _requestedStats = [];
    private bool StatsDeferred => DeferStatsUntilShown && !_fullHistoryRequested;
    private bool NeedsStats(StatsPage page) =>
        !DeferStatsUntilShown || (_statsCards is not null && _homeDeckGames is null && _requestedStats.Contains(page));

    private void RequestStats(StatsPage page, Action build)
    {
        if (!DeferStatsUntilShown)
        {
            return;
        }

        var firstVisit = _requestedStats.Add(page);
        if (StatsDeferred || _statsStale)
        {
            RefreshMyStatsAsync(requireAll: true).Forget("My Stats load");
        }
        else if (firstVisit && NeedsStats(page))
        {
            // With a read still in flight, its completion picks up all requested pages.
            build();
        }
    }

    /// <summary>
    /// Brings the My Stats pages up to date: reloads every game only after the history changed, otherwise rebuilds
    /// just what a new card database or Solo/Duos switch affects (other refreshes, e.g. the History filter, cost nothing).
    /// </summary>
    private async Task RefreshMyStatsAsync(bool requireAll = false)
    {
        if (requireAll && StatsDeferred)
        {
            _fullHistoryRequested = true;
            _statsStale = true;
        }

        if (_statsStale)
        {
            _statsStale = false;
            var load = ++_statsLoad;
            var decksOnly = StatsDeferred;
            IReadOnlyList<GameRecord> games;
            try
            {
                games = await Background.RunAsync(() => decksOnly ? _history.WithDecks() : _history.Recent(int.MaxValue)).ConfigureAwait(true);
            }
            catch
            {
                if (load == _statsLoad)
                {
                    _statsStale = true;
                }

                throw;
            }

            if (load != _statsLoad)
            {
                return;
            }

            // Never use the home page's deck subset to step between matches or calculate other stats.
            _homeDeckGames = decksOnly ? games : null;
            _allGames = decksOnly ? [] : games;
            _statsCards = _cards;
            if (!decksOnly && MatchOpen)
            {
                RefreshMatchNeighbours();
            }

            RebuildMyStats();
        }
        else if (_statsCards is not null && !ReferenceEquals(_statsCards, _cards))
        {
            _statsCards = _cards;
            RebuildMyStats();
        }
        else if (_statsBgMode != BgMode)
        {
            RebuildBattlegroundsStats();
        }
    }

    private void RebuildMyStats()
    {
        RebuildBattlegroundsStats();
        RebuildConstructedPage();
        RebuildArenaStats();
        RebuildBrawlStats();
    }

    /// <summary>Builds a page off the UI thread; the returned action applies the result unless a newer build started.</summary>
    private readonly Lock _statsBuildGate = new();

    private void RunStatsBuild(StatsPage page, Func<Action> build) =>
        BuildStatsPageAsync((int)page, build).Forget("My Stats build");

    private async Task BuildStatsPageAsync(int page, Func<Action> build)
    {
        int generation;
        lock (_statsBuildGate)
        {
            generation = ++_statsBuilds[page];
        }

        try
        {
            var apply = await Background.RunAsync(build).ConfigureAwait(true);
            // Without a UI thread (tests, renders before the window) two builds can finish on two threads: the check and
            // the apply go together, so a stale build never lands after a newer one.
            lock (_statsBuildGate)
            {
                if (generation == _statsBuilds[page])
                {
                    apply();
                }
            }
        }
        catch (Exception ex)
        {
            Diag.Error("My Stats build failed", ex);
        }
    }

    private static StatsPeriod ParsePeriod(object? p) => Enum.TryParse<StatsPeriod>(p as string, out var period) ? period : StatsPeriod.All;

    /// <summary>The loaded Constructed meta when it is the tab's format (else nothing to compare with).</summary>
    private ConstructedMeta? ConstructedMetaFor(string format) =>
        ConstructedMeta.FormatKeyOf(format) is { } key && _constructedMetas.TryGetValue(key, out var meta) ? meta : null;

    private static StatGroupRow Group(GroupStats g, string cardId, string label) => new(
        label,
        cardId,
        Loc.P("Stats.Games", g.Record.Games),
        $"{g.Record.Wins}–{g.Record.Losses}",
        Percent(g.Record.WinRate),
        g.Record.WinRate ?? 0,
        VsGlobal.Of(g.Record.WinRate, g.GlobalWinRate, lowerIsBetter: false, "0", percent: true),
        g.Record.Games);

    private static string Percent(double? value) => value is { } v ? v.ToString("P0", CultureInfo.CurrentCulture) : "—";

    private static string Signed(int value) => value > 0 ? $"+{value:N0}" : value < 0 ? $"−{-value:N0}" : "±0";

    internal static string Hours(TimeSpan time) => time.TotalHours >= 1
        ? Loc.F("Stats.Hours", (int)time.TotalHours, time.Minutes)
        : Loc.F("Stats.Minutes", (int)time.TotalMinutes);
}

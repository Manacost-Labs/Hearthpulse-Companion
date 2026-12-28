using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// The "Read data from the game client" switch (Settings → Data, <see cref="AppSettings.ReadGameMemory"/>,
/// docs/adr/0006-client-read-only.md) and what follows from it on the pages that show values read from the client: with
/// reading off, the collection, the achievements, the Battlegrounds rating and the Constructed rank say so and where to
/// turn it back on, instead of waiting for a read that will not come.
/// <para>
/// A rating or rank block keeps one reason line while reading is off: <see cref="RatingOffReason"/> and
/// <see cref="RankOffReason"/> (the coordinator's rule for blocks hidden for having no rating: with reading off they stay,
/// with this line alone).
/// </para>
/// </summary>
public sealed partial class MainViewModel
{
    private bool _gameMemorySupported = HearthstoneMemory.IsSupported;

    /// <summary>The switch, on by default; the host applies a change (<see cref="GameMemoryChanged"/>).</summary>
    public bool ReadGameMemory
    {
        get => Settings.ReadGameMemory;
        set
        {
            if (Settings.ReadGameMemory == value)
            {
                return;
            }

            Settings.ReadGameMemory = value;
            Raise();
            Raise(nameof(GameMemoryOff));
            RaiseCollectionStatus();
            RaiseAchievementsStatus();
            RaiseClientReadStatus();
            GameMemoryChanged?.Invoke();
        }
    }

    /// <summary>
    /// Whether this system can read the game client at all (Windows and Linux, <see cref="HearthstoneMemory.IsSupported"/>). The host
    /// leaves the default; a test or a render scene sets it to see another system. It sets
    /// <see cref="CollectionReadable"/> and <see cref="AchievementsReadable"/> with it.
    /// </summary>
    public bool GameMemorySupported
    {
        get => _gameMemorySupported;
        set
        {
            if (!Set(ref _gameMemorySupported, value))
            {
                return;
            }

            Raise(nameof(GameMemoryUnsupported));
            CollectionReadable = value;
            AchievementsReadable = value;
            RaiseClientReadStatus();
        }
    }

    /// <summary>This system cannot read the client: Settings → Data and the Arena switch say what it does not get.</summary>
    public bool GameMemoryUnsupported => !_gameMemorySupported;

    /// <summary>Reading the client is turned off: the pages that need it say so.</summary>
    public bool GameMemoryOff => !Settings.ReadGameMemory;

    /// <summary>No value from the client will come: this system cannot read it, or reading is turned off.</summary>
    private bool ClientNotRead => !_gameMemorySupported || GameMemoryOff;

    /// <summary>The short note a rating or rank tile shows when <see cref="ClientNotRead"/>; empty otherwise.</summary>
    private string ClientNotReadNote => !_gameMemorySupported ? Loc.T("Main.Tile.Unsupported") : GameMemoryOff ? Loc.T("Main.Tile.ReadingOff") : string.Empty;

    /// <summary>
    /// The switch is offered where the client can be read at all (Windows and Linux), and anywhere it is off, so that it can be
    /// turned back on where the pages send the player.
    /// </summary>
    public bool GameMemorySwitchShown => _gameMemorySupported || GameMemoryOff;

    /// <summary>The switch changed: the host tells the session at once and saves the settings.</summary>
    public event Action? GameMemoryChanged;

    /// <summary>
    /// Why a Battlegrounds rating block has no new rating: a system that cannot read the client (macOS), or reading
    /// turned off with the way back; empty while the client is read.
    /// </summary>
    public string RatingOffReason => !_gameMemorySupported ? Loc.T("Stats.Bg.RatingUnsupported") : GameMemoryOff ? Loc.T("Stats.Bg.RatingOff") : string.Empty;

    /// <summary>Why a Constructed rank block has no new rank, as <see cref="RatingOffReason"/>; empty while the client is read.</summary>
    public string RankOffReason => !_gameMemorySupported ? Loc.T("Stats.Ct.RankUnsupported") : GameMemoryOff ? Loc.T("Stats.Ct.RankOff") : string.Empty;

    /// <summary>The empty rating charts (home, My stats): play rated games, or with no client read <see cref="RatingOffReason"/>.</summary>
    public string BgRatingEmpty => ClientNotRead ? RatingOffReason : Loc.T("Stats.Bg.RatingEmpty");

    /// <summary>My stats' MMR chart draws a line from two points; one point alone shows as a compact line of text instead (Graphite).</summary>
    public bool BgRatingLine => _bgRatingChart.Count >= 2;

    /// <summary>The compact box in place of the MMR chart: the one game's rating, or <see cref="BgRatingEmpty"/>.</summary>
    public string BgRatingNote => _bgRatingChart.Count == 1 && !ClientNotRead
        ? Loc.F("Stats.Bg.RatingOnePoint", _bgRatingChart[0].ChartLabel)
        : BgRatingEmpty;

    /// <summary>My stats' MMR chart draws earlier games while the client is not read: <see cref="RatingOffReason"/> stands over it. Without a line <see cref="BgRatingNote"/> says it, once.</summary>
    public bool BgRatingOffShown => ClientNotRead && BgRatingLine;

    /// <summary>Home's rating chart draws earlier games while the client is not read (two points or more): the reason stands over it.</summary>
    public bool HomeRatingOffShown => ClientNotRead && _ratingPoints.Count >= 2;

    /// <summary>The empty rank chart: play ranked games, or with no client read <see cref="RankOffReason"/>.</summary>
    public string CtRankEmpty => ClientNotRead ? RankOffReason : Loc.T("Stats.Ct.RankEmpty");

    /// <summary>The rank chart draws a line from two points, as <see cref="BgRatingLine"/>.</summary>
    public bool CtRankLine => _ctRankChart.Count >= 2;

    /// <summary>The compact box in place of the rank chart: the one game's rank, or <see cref="CtRankEmpty"/>.</summary>
    public string CtRankNote => _ctRankChart.Count == 1 && !ClientNotRead
        ? Loc.F("Stats.Ct.RankOnePoint", _ctRankChart[0].ChartLabel)
        : CtRankEmpty;

    /// <summary>The rank chart has earlier games' points while the client is not read: <see cref="RankOffReason"/> stands over them.</summary>
    public bool CtRankOffShown => ClientNotRead && CtRankLine;

    /// <summary>
    /// Home's rating tile, the last of the strip: the solo rating and the session's change (coloured, the number stays
    /// plain), or with no client read why no rating comes; without a solo rating the Duos one; without either a muted
    /// "—" that says how one comes (Graphite: the strip keeps its four cells).
    /// </summary>
    private StatTile RatingTile() =>
        ClientNotRead ? new StatTile(Loc.T("Main.Tile.SoloRating"), SoloRating, ClientNotReadNote)
        : SoloRating != "—" ? new StatTile(Loc.T("Main.Tile.SoloRating"), SoloRating, SessionDelta, DetailSign: SessionDeltaValue)
        : DuosRating != "—" ? new StatTile(Loc.T("Main.Tile.DuosRating"), DuosRating, string.Empty)
        : new StatTile(Loc.T("Main.Tile.BgRating"), "—", Loc.T("Main.Tile.NoRating"), Missing: true);

    /// <summary>
    /// Home's other three tiles (Graphite): the games (all time, today's under it), the win rate of the last 7 days with
    /// its change on the 7 before, and the average Battlegrounds place of the last 7 days with the top-4 share.
    /// </summary>
    public static StatTile[] HomeTiles(IReadOnlyList<GameRecord> recent, int total, DateTime today)
    {
        var played = recent.Where(g => !g.IsAbandoned).ToList();
        var todays = played.Where(g => g.StartedAt.Date == today).ToList();
        var todayBg = todays.Where(g => g.IsBattlegrounds && g.Placement > 0).ToList();
        var todayLine = todays.Count == 0 ? Loc.T("Main.Tile.NoneToday")
            : todayBg.Count == todays.Count ? Loc.F("Main.Tile.TodayLine", todays.Count) + " · " + Loc.F("Main.Tile.BgAvg", todayBg.Average(g => g.Placement))
            : Loc.F("Main.Tile.TodayLine", todays.Count) + $" · {todays.Count(g => g.Result == "Win")}–{todays.Count(g => g.Result == "Loss")}";
        var games = new StatTile(Loc.T("Main.Tile.Games"), total.ToString("N0", CultureInfo.CurrentCulture), todayLine);

        var week = today.AddDays(-6);
        bool Decided(GameRecord g) => !g.IsBattlegrounds && g.Result is "Win" or "Loss";
        var thisWeek = played.Where(g => g.StartedAt >= week && Decided(g)).ToList();
        var lastWeek = played.Where(g => g.StartedAt >= week.AddDays(-7) && g.StartedAt < week && Decided(g)).ToList();
        StatTile winRate;
        if (thisWeek.Count == 0)
        {
            winRate = new StatTile(Loc.T("Main.Tile.WinRate"), "—", Loc.T("Main.Tile.NoGamesWeek"), Missing: true);
        }
        else
        {
            var rate = (double)thisWeek.Count(g => g.Result == "Win") / thisWeek.Count;
            var record = $"{thisWeek.Count(g => g.Result == "Win")}–{thisWeek.Count(g => g.Result == "Loss")}";
            if (lastWeek.Count == 0)
            {
                winRate = new StatTile(Loc.T("Main.Tile.WinRate"), rate.ToString("P0", CultureInfo.CurrentCulture), record);
            }
            else
            {
                var points = (int)Math.Round((rate - ((double)lastWeek.Count(g => g.Result == "Win") / lastWeek.Count)) * 100);
                winRate = new StatTile(Loc.T("Main.Tile.WinRate"), rate.ToString("P0", CultureInfo.CurrentCulture),
                    record + " · " + Loc.F("Main.Tile.WinRateChange", points), DetailSign: Math.Sign(points));
            }
        }

        var bg = played.Where(g => g.StartedAt >= week && g.IsBattlegrounds && g.Placement > 0).ToList();
        var place = bg.Count == 0
            ? new StatTile(Loc.T("Main.Tile.AvgPlace"), "—", Loc.T("Main.Tile.NoBgWeek"), Missing: true)
            : new StatTile(Loc.T("Main.Tile.AvgPlace"), bg.Average(g => g.Placement).ToString("0.0", CultureInfo.CurrentCulture),
                Loc.F("Main.Tile.Top4Week", (double)bg.Count(g => g.Placement <= 4) / bg.Count));
        return [games, winRate, place];
    }

    /// <summary>Whether the client is read changed (the switch or the system): the rating and rank blocks follow.</summary>
    private void RaiseClientReadStatus()
    {
        Raise(nameof(GameMemorySwitchShown));
        Raise(nameof(RatingOffReason));
        Raise(nameof(RankOffReason));
        Raise(nameof(BgRatingEmpty));
        Raise(nameof(BgRatingNote));
        Raise(nameof(BgRatingOffShown));
        Raise(nameof(BgRatingShown));
        Raise(nameof(HomeRatingOffShown));
        Raise(nameof(CtRankEmpty));
        Raise(nameof(CtRankNote));
        Raise(nameof(CtRankOffShown));
        RebuildBattlegroundsStats();
        RebuildConstructedStats();
        ShowSoloRatingTile();
    }

    /// <summary>The switch moved: home's solo tile follows in place, without reading the history again.</summary>
    private void ShowSoloRatingTile()
    {
        if (OverviewTiles.Count > 0)
        {
            OverviewTiles = [.. _overviewOtherTiles, RatingTile()];
        }

        ShowHomeBand();
    }
}

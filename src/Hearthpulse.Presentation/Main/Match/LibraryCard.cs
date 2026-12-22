#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main.Home;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>The heading over a day's first game in the list: the day and how its listed games went.</summary>
public sealed record LibraryDay(string Title, string Summary) : IImmutableView;

/// <summary>The actions a key takes on a focused game card (<see cref="ReplayLibraryViewModel.CardKeyFor"/>).</summary>
public enum CardKey
{
    Star,
    Share,
    Delete,
    OpenOnSite,
}

/// <summary>What a library card is doing with the site (plan 2.2).</summary>
public enum SiteWork
{
    None,
    Uploading,
    Removing,
}

/// <summary>
/// One game of the replay library (<c>docs/replay-library.md</c>): the History row (Recent) or the file's summary
/// (Saved, Imported). Its table may arrive after the card is shown; the star and the confirmation change in place.
/// </summary>
public sealed class LibraryCard : Observable
{
    private Func<HomeTable>? _makeTable;
    private HomeTable? _table;
    private LibraryDay? _day;
    private bool _starred;
    private bool _hasReplay;
    private string _confirmText = string.Empty;
    private string _confirmLabel = string.Empty;

    public LibraryCard(ReplayShelf shelf, string? fileName, string? historyKey, bool battlegrounds)
    {
        Shelf = shelf;
        FileName = fileName;
        HistoryKey = historyKey;
        IsBattlegrounds = battlegrounds;
        _hasReplay = fileName is not null;
    }

    public ReplayShelf Shelf { get; }

    /// <summary>The replay file's name (in its shelf's folder; a History game's may be gone), null when none was recorded.</summary>
    public string? FileName { get; }

    /// <summary>The History game's key, when the card is one (Saved cards of a game still in History have it too).</summary>
    public string? HistoryKey { get; }

    public bool IsBattlegrounds { get; }

    public bool IsConstructed => !IsBattlegrounds;

    public string HeroCardId { get; init; } = string.Empty;

    /// <summary>BG: the hero; Constructed: the deck, else the class.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>The facts under the name ("Рейтинговая, Стандартный, против Друид, 12 ходов, 27 мин"); <see cref="CaptionNarrow"/> has the time in it.</summary>
    public string Caption { get; init; } = string.Empty;

    public string CaptionNarrow => Time.Length == 0 ? Caption : Caption.Length == 0 ? Time : $"{Caption}, {Time}";

    /// <summary>The mode's name ("Battlegrounds"), which a plain Battlegrounds caption leaves out: the search still finds it.</summary>
    internal string ModeText { get; init; } = string.Empty;

    /// <summary>Constructed: the opponent's hero portrait overlapping ours ("" when unknown).</summary>
    public string OpponentHeroCardId { get; init; } = string.Empty;

    /// <summary>"vs Druid": the tooltips and the search.</summary>
    public string Opponent { get; init; } = string.Empty;

    public string OpponentTip { get; init; } = string.Empty;

    public string OpponentArchetype { get; init; } = string.Empty;

    public string Result { get; init; } = string.Empty;

    public string ResultKey { get; init; } = string.Empty;

    /// <summary>The place as a number; empty for a game without places, which shows <see cref="ResultGlyph"/>.</summary>
    public string Place { get; init; } = string.Empty;

    /// <summary>A check for a win, a cross for a loss, a dash for anything else.</summary>
    public string ResultGlyph => Place.Length > 0 ? string.Empty : ResultKey switch { "Win" => "\U000F012C", "Loss" => "\U000F0156", _ => "\U000F0374" };

    public bool Won => ResultKey == "Win";

    public bool Lost => ResultKey == "Loss";

    public string Rating { get; init; } = string.Empty;

    public int RatingValue { get; init; }

    /// <summary>The day and the time in words ("today 14:32"), for a screen reader and the search.</summary>
    public string When { get; init; } = string.Empty;

    /// <summary>The time alone: the day is over the row.</summary>
    public string Time { get; init; } = string.Empty;

    /// <summary>The game's local day; null when the file does not say.</summary>
    internal DateTime? Date { get; init; }

    /// <summary>The game as a record, a file's included (<see cref="Game"/> is a History row only).</summary>
    internal GameRecord? Record { get; init; }

    /// <summary>The day's heading, on the first of its games in the list as shown; null on the others.</summary>
    public LibraryDay? Day
    {
        get => _day;
        internal set
        {
            if (Set(ref _day, value))
            {
                Raise(nameof(HasDay));
            }
        }
    }

    public bool HasDay => _day is not null;

    public bool CanDelete => Shelf == ReplayShelf.Imported;

    /// <summary>Newest first: the start time (yyyyMMddHHmmss), else the file name.</summary>
    internal string SortKey { get; init; } = string.Empty;

    /// <summary>
    /// The board or the cards the game left. Made when a row first asks for it: a list of hundreds shows a dozen. Empty,
    /// without the "not saved" line, while it is still being read.
    /// </summary>
    public HomeTable Table => _table ??= _makeTable?.Invoke() ?? HomeTable.Empty;

    /// <summary>What the table is to a screen reader; the time tells two games of one hero apart.</summary>
    public string TableTitle => Table.TitleOf(RowText.Join(Title, Result, When));

    /// <summary>A replay file is there (or its starred copy): star and Share show, else the "no replay" mark.</summary>
    public bool HasReplay
    {
        get => _hasReplay;
        internal set
        {
            if (Set(ref _hasReplay, value))
            {
                Raise(nameof(NoReplay));
                Raise(nameof(CanUpload));
            }
        }
    }

    public bool NoReplay => !_hasReplay;

    public bool Starred
    {
        get => _starred;
        internal set
        {
            if (Set(ref _starred, value))
            {
                Raise(nameof(StarTip));
                Raise(nameof(StarGlyph));
            }
        }
    }

    /// <summary>MDI star (saved) or star-outline.</summary>
    public string StarGlyph => _starred ? "\U000F04CE" : "\U000F04D2";

    public string StarTip => _starred ? Loc.T("Library.Star.Remove") : Loc.T("Library.Star.Add");

    private string _siteUrl = string.Empty;

    /// <summary>The replay's public link once it was uploaded to the site (plan 2.2); empty when it was not.</summary>
    public string SiteUrl
    {
        get => _siteUrl;
        set
        {
            if (Set(ref _siteUrl, value))
            {
                if (PendingSiteAction)
                {
                    DismissConfirmation();
                }

                Raise(nameof(OnSite));
                Raise(nameof(SiteGlyph));
                Raise(nameof(SiteTip));
            }
        }
    }

    public bool OnSite => _siteUrl.Length > 0;

    /// <summary>
    /// A star also copies imported files. Only a History row proves that a saved copy belongs to this player.
    /// </summary>
    public bool CanUpload => _hasReplay && (Shelf == ReplayShelf.Recent || (Shelf == ReplayShelf.Saved && HistoryKey is not null));

    private SiteWork _siteWork;

    /// <summary>An upload or a delete under way: the button then cancels the upload, or waits for the delete.</summary>
    public SiteWork SiteWork
    {
        get => _siteWork;
        internal set
        {
            if (Set(ref _siteWork, value))
            {
                Raise(nameof(SiteGlyph));
                Raise(nameof(SiteTip));
                Raise(nameof(IsSiteBusy));
            }
        }
    }

    /// <summary>The row keeps its buttons in view meanwhile: one of them stops the upload.</summary>
    public bool IsSiteBusy => _siteWork != SiteWork.None;

    /// <summary>Cancels the upload under way (null when none).</summary>
    internal CancellationTokenSource? SiteCancel { get; set; }

    /// <summary>mdi-cloud-upload, mdi-cloud-off-outline once it is on the site, mdi-close while uploading, mdi-cloud-sync while deleting.</summary>
    public string SiteGlyph => _siteWork switch
    {
        SiteWork.Uploading => "\U000F0156",
        SiteWork.Removing => "\U000F063F",
        _ => OnSite ? "\U000F0164" : "\U000F0167",
    };

    public string SiteTip => _siteWork switch
    {
        SiteWork.Uploading => Loc.T("Library.Site.Uploading"),
        SiteWork.Removing => Loc.T("Library.Site.Removing"),
        _ => OnSite ? Loc.F("Library.Site.RemoveTip", _siteUrl) : Loc.T("Library.Site.UploadTip"),
    };

    /// <summary>The question asked inside the card before a delete (empty: none asked).</summary>
    public string ConfirmText
    {
        get => _confirmText;
        internal set
        {
            if (Set(ref _confirmText, value))
            {
                Raise(nameof(Confirming));
            }
        }
    }

    public bool Confirming => _confirmText.Length > 0;

    /// <summary>The card to a screen reader and an agent: "Shudderwock, 2nd, yesterday 21:40, 14 turns, 25 min, +38".</summary>
    public string AccessibleName => RowText.Join(Title, Result, When, Caption, Rating);

    public string CancelName => RowText.Action("Library.ConfirmNo", Title);

    /// <summary>WPF names the list's rows by it.</summary>
    public override string ToString() => AccessibleName;

    /// <summary>The confirm button's word for the question asked: "Delete", "Upload", "Remove from site".</summary>
    public string ConfirmLabel
    {
        get => _confirmLabel;
        internal set => Set(ref _confirmLabel, value);
    }

    /// <summary>What the confirm button does.</summary>
    internal Action? PendingConfirm { get; set; }
    internal bool PendingSiteAction { get; set; }

    internal void DismissConfirmation()
    {
        PendingSiteAction = false;
        PendingConfirm = null;
        ConfirmText = string.Empty;
    }

    private ProfileMarker? _profile;

    /// <summary>The History row behind the card, for its profile marker; null for a file without a row.</summary>
    internal Core.Data.GameRecord? Game { get; init; }

    /// <summary>Where the game stands with the hearthpulse.net profile (sent, waiting, not sent and why); null: no marker.</summary>
    public ProfileMarker? Profile
    {
        get => _profile;
        internal set
        {
            if (_profile != value)
            {
                _profile = value;
                Raise();
                Raise(nameof(HasProfile));
            }
        }
    }

    public bool HasProfile => _profile is not null;

    /// <summary>The table, made when it is first shown.</summary>
    internal void SetTable(Func<HomeTable> make)
    {
        _makeTable = make;
        _table = null;
        Raise(nameof(Table));
        Raise(nameof(TableTitle));
    }

    private string? _searchText;

    /// <summary>What the search looks in: everything the row says, the day and the mode it leaves out.</summary>
    internal string SearchText => _searchText ??= string.Join('\n',
        Title, Caption.Replace('\u00A0', ' '), ModeText, Opponent, OpponentArchetype, Result, When,
        Date is { } day ? GameWords.DayTitle(day, DateTime.Today) : string.Empty);
}

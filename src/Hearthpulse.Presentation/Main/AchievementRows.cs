#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Progression;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>Overall progress (completed X of Y, points) and per-category progress bars.</summary>
public sealed record AchievementSummaryView(
    string Points, string Of, double Share, string Completed, string CompletedShareText,
    IReadOnlyList<AchievementCategoryRow> Categories, double GraphicsOpacity) : IImmutableView
{
    public static AchievementSummaryView Empty { get; } = new(string.Empty, string.Empty, 0, string.Empty, string.Empty, [], 1);
}

/// <summary>One category in the top summary card: its icon, name, completed count, progress bar and points.</summary>
public sealed record AchievementCategoryRow(
    string Key, string Title, string Glyph, string Line, string Fraction, double Share, bool IsSelected, string Name, double GraphicsOpacity) : IImmutableView
{
    /// <summary>The category's pin (<c>Assets/ModeIcons/mode-&lt;Art&gt;.png</c>) beside its name.</summary>
    public string Art { get; init; } = string.Empty;
}

/// <summary>A subcategory in the browse view's section list.</summary>
public sealed record AchievementSubcategoryRow(
    string Key, string Title, string Count, double Share, bool IsSelected, string Name, string Chip, double GraphicsOpacity) : IImmutableView;

/// <summary>A section heading inside the virtualized browse list (same height as an <see cref="AchievementRow"/>).</summary>
public sealed record AchievementSectionRow(string Title) : IImmutableView;

/// <summary>A completed tier row used by the Recap ("Wrapped") page.</summary>
public sealed record AchievementRecentRow(string Title, bool Muted, string Path, string Date, string Points, string Tip) : IImmutableView;

/// <summary>
/// One achievement chain as a row in the tracked block or the main list: name, what to do, progress bar with numbers,
/// and reward; finished rows stay visually calm while rows close to done are highlighted.
/// </summary>
public sealed class AchievementRow : Observable
{
    /// <summary>Share at or above which an unfinished multi-step achievement is highlighted as close to done.</summary>
    public const double CloseToDoneThreshold = 0.75;

    public const string StarOn = "\U000F04CE";

    public const string StarOff = "\U000F04D2";

    private bool _tracked;
    private bool _starEnabled = true;

    internal AchievementRow(AchievementChain chain, string path, AchievementGain? gain, double graphicsOpacity)
    {
        HeadId = chain.HeadId;
        Key = chain.HeadId.ToString(CultureInfo.InvariantCulture);
        Secret = chain is { Hidden: true, Completed: false };
        var missingName = Secret || chain.Current.Name.Length == 0;
        Title = missingName ? Loc.T("Achievements.Hidden") : chain.Current.Name;
        Muted = missingName;
        Done = chain.Completed;
        CalmTitle = Muted || Done;
        Description = Secret ? Loc.T("Achievements.HiddenNote") : AchievementText.Describe(chain.Current);
        Level = !Secret && chain.Tiers.Count > 1
            ? Loc.F("Achievements.Level", Done ? chain.Tiers.Count : Math.Min(chain.CompletedTiers + 1, chain.Tiers.Count), chain.Tiers.Count)
            : string.Empty;
        Path = path;
        Binary = chain.Current.Quota <= 0;
        Share = Done ? 1 : chain.Quota > 0 ? Math.Clamp((double)chain.Progress / chain.Quota, 0, 1) : 0;
        ShowsBar = !Secret;
        ShowsActiveBar = !Secret && !Done;
        ShowsCalmBar = !Secret && Done;
        IsCloseToDone = !Done && !Secret && chain.Quota >= 2 && Share >= CloseToDoneThreshold;
        Percent = (Done ? 1 : chain.Quota > 0 ? Math.Clamp((long)chain.Progress * 100 / chain.Quota, 0, 99) / 100.0 : 0)
            .ToString("P0", CultureInfo.CurrentCulture);
        ProgressText = Secret ? string.Empty
            : Done ? (chain.Quota > 1 ? Loc.F("Achievements.Progress", chain.Quota, chain.Quota) : Loc.T("Achievements.Done"))
            : Loc.F("Achievements.Progress", chain.Progress, chain.Quota);
        ProgressShort = Secret ? string.Empty : Done ? Loc.T("Achievements.Done") : ProgressText;
        Points = Secret ? string.Empty
            : Done ? (chain.PointsEarned > 0 ? Loc.P("Achievements.PointsCount", chain.PointsEarned) : Loc.T("Achievements.NoPoints"))
            : (chain.Current.Points > 0 ? Loc.P("Achievements.Reward", chain.Current.Points) : Loc.T("Achievements.NoPoints"));
        Date = Done && chain.CompletedAt is { } at ? Loc.F("Achievements.CompletedOn", at.ToLocalTime()) : string.Empty;
        GraphicsOpacity = graphicsOpacity;

        if (gain is not null)
        {
            GainValue = gain.Tiers > 0 ? Loc.P("Achievements.Gain.Tiers", gain.Tiers) : Loc.F("Achievements.Gain.Progress", gain.Progress);
            var when = When(gain.At);
            GainRest = Loc.F("Achievements.Gain.Line", string.Empty, when);
            GainLine = Loc.F("Achievements.Gain.Line", GainValue, when);
        }
        else
        {
            GainValue = string.Empty;
            GainRest = string.Empty;
            GainLine = string.Empty;
        }

        Detail = Level.Length > 0 ? Loc.F("Achievements.Detail", Level, Path) : Path;
        Tip = string.Join(Environment.NewLine, new[] { Title, Description, Level, ProgressText, Points, Date }
            .Where(line => line.Length > 0));
    }

    public int HeadId { get; }

    public string Key { get; }

    public bool Secret { get; }

    public string Title { get; }

    public bool Muted { get; }

    /// <summary>Finished or secret placeholder names render in muted parchment so completed rows stay visually calm.</summary>
    public bool CalmTitle { get; }

    public string Description { get; }

    public string Level { get; }

    public bool HasLevel => Level.Length > 0;

    public string Path { get; }

    public string Detail { get; }

    public bool Done { get; }

    public bool Binary { get; }

    public bool ShowsBar { get; }

    public bool ShowsActiveBar { get; }

    public bool ShowsCalmBar { get; }

    /// <summary>Unfinished achievement at or above <see cref="CloseToDoneThreshold"/> with a multi-step quota.</summary>
    public bool IsCloseToDone { get; }

    public double Share { get; }

    public string Percent { get; }

    public string ProgressText { get; }

    public string ProgressShort { get; }

    public string Points { get; }

    public string Date { get; }

    public bool HasDate => Date.Length > 0;

    public string GainValue { get; }

    public string GainRest { get; }

    public string GainLine { get; }

    public bool HasGain => GainValue.Length > 0;

    public double GraphicsOpacity { get; }

    public string Tip { get; }

    public bool CanStar => !Secret || _tracked;

    public bool Tracked
    {
        get => _tracked;
        private set
        {
            if (Set(ref _tracked, value))
            {
                Raise(nameof(StarGlyph));
                Raise(nameof(CanStar));
                Raise(nameof(StarName));
                Raise(nameof(StarTip));
            }
        }
    }

    public bool StarEnabled
    {
        get => _starEnabled;
        private set
        {
            if (Set(ref _starEnabled, value))
            {
                Raise(nameof(StarTip));
            }
        }
    }

    public string StarGlyph => _tracked ? StarOn : StarOff;

    public string StarName => Loc.F(_tracked ? "Achievements.Star.Remove" : "Achievements.Star.Add", Title);

    public string StarTip => _starEnabled ? StarName : Loc.P("Achievements.Star.Limit", AppSettings.MaxTrackedAchievements);

    internal void SetStar(bool tracked, bool enabled)
    {
        Tracked = tracked;
        StarEnabled = tracked || enabled;
    }

    internal static string When(DateTime at)
    {
        var local = at.Kind == DateTimeKind.Local ? at : DateTime.SpecifyKind(at, DateTimeKind.Utc).ToLocalTime();
        var today = DateTime.Today;
        return local.Date == today ? Loc.F("Achievements.Gain.Today", local)
            : local.Date == today.AddDays(-1) ? Loc.T("Achievements.Gain.Yesterday")
            : local.Year == today.Year ? Loc.F("Achievements.Gain.Date", local)
            : Loc.F("Achievements.Gain.DateYear", local);
    }
}

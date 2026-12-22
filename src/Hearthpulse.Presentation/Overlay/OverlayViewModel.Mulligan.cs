using System.Globalization;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The medal over one offered card: how much keeping it is worth as a letter, the number the letter comes from, and the
/// player's own choice; the call in words, the win rate and the rest are in the tooltip.
/// </summary>
/// <param name="Letter">S to D (<see cref="MulliganGuide.TierOf(MulliganView, MulliganCardStat)"/>); empty without numbers.</param>
/// <param name="Number">What keeping is worth against replacing, in points ("+3.1"); empty without a number of its own.</param>
/// <param name="Take">The guide says keep: the medal is filled. Several cards of a hand can be.</param>
/// <param name="Kept">The player's current choice (starts as the recommendation; a click toggles it).</param>
/// <param name="Mark">That choice drawn, only once the player clicked: until then it repeats the advice.</param>
public sealed record MulliganPlate(
    int EntityId,
    string Name,
    string Letter,
    string Number,
    bool Take,
    bool Kept,
    PlayerMark Mark,
    string Tooltip) : IImmutableView
{
    /// <summary>"Frostbolt, Grade A: +4.2, recommended" and the player's choice once they made one.</summary>
    public string AccessibleName => $"{Name}, {MedalLayout.Name(Letter, Number, Take)}" + Mark switch
    {
        PlayerMark.Kept => ", " + Loc.T("Mulligan.Mark.Kept"),
        PlayerMark.Replaced => ", " + Loc.T("Mulligan.Mark.Replaced"),
        _ => string.Empty,
    };
}

/// <summary>
/// The mulligan medals (MulliganPanel.xaml): one over each offered card, lined up with the cards of the mulligan screen,
/// and one summary line. It is up while the local MULLIGAN_STATE is INPUT or DEALING (gone at WAITING), with or without numbers.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>Width of the row of offered cards on the mulligan screen, in units of a 1080-high screen: 3 cards 340 apart, 4 cards 255.</summary>
    public const double MulliganRowGameWidth = 1020;

    /// <summary>
    /// Top of the summary panel (<c>mulligan-summary</c>) on the mulligan screen, in units of a 1080-high screen: the
    /// default margin of both overlay files. The panel is anchored to the game, so its top stays here at any overlay
    /// scale and only its height grows with the scale.
    /// </summary>
    public const double MulliganSummaryTop = 700;

    /// <summary>
    /// Where the Confirm button's zone begins on the mulligan screen, in the same units (the button is drawn at about
    /// 815-885; an estimate from the screen's layout, not a measured frame). The one-line summary must end above it at the
    /// largest overlay scale.
    /// </summary>
    public const double MulliganConfirmTop = 800;

    private double _mulliganRowWidth = MulliganRowGameWidth;

    private bool _showMulligan;
    private bool _showMulliganBars;
    private double _medalZoom = 1;
    private SyncList<MulliganPlate> _mulliganCards = [];
    private string _mulliganSummary = string.Empty;
    private string _mulliganImpact = string.Empty;
    private string _mulliganSource = string.Empty;
    private string _mulliganScopeLine = string.Empty;
    private string _mulliganDetails = string.Empty;
    private bool _mulliganImpactGood;
    private bool _mulliganImpactBad;
    private MulliganView? _mulligan;
    private string? _mulliganHand;
    private string? _mulliganPrint;
    private bool _mulliganTouched;
    private bool _mulliganOffNoted;
    private readonly HashSet<int> _mulliganKept = new();
    private RelayCommand? _toggleMulliganCard;

    public bool ShowMulligan { get => _showMulligan; private set => Set(ref _showMulligan, value); }

    /// <summary>
    /// The medals over the cards, only with numbers to show: without them the summary says so once ("No mulligan stats for
    /// this deck yet", O-13).
    /// </summary>
    public bool ShowMulliganBars { get => _showMulliganBars; private set => Set(ref _showMulliganBars, value); }

    /// <summary>
    /// The medals' row in its own units (inside <see cref="MedalZoom"/>): the game's card row, whatever the player's
    /// overlay scale (which only sizes the medals), so each medal stays over its card.
    /// </summary>
    public double MulliganRowWidth { get => _mulliganRowWidth; private set => Set(ref _mulliganRowWidth, value); }

    /// <summary>What the medals of the mulligan and the Arena draft are scaled by on top of the overlay scale (<see cref="MedalLayout.Zoom"/>).</summary>
    public double MedalZoom { get => _medalZoom; private set => Set(ref _medalZoom, value); }

    /// <summary>Changes in place: a click on one medal leaves the others' visuals alone.</summary>
    public IReadOnlyList<MulliganPlate> MulliganCards => _mulliganCards;

    /// <summary>The number of the summary, "+2.1%", on its token; empty without numbers (<see cref="MulliganSummary"/> says why).</summary>
    public string MulliganImpact { get => _mulliganImpact; private set => Set(ref _mulliganImpact, value); }

    /// <summary>"Expected impact of your keeps: +2.1%", or why there are no numbers.</summary>
    public string MulliganSummary { get => _mulliganSummary; private set => Set(ref _mulliganSummary, value); }

    /// <summary>"Egg Death Knight · HSReplay Legend EU · on the coin", "Arena · card win rate when drawn" (small, under the summary).</summary>
    public string MulliganSource { get => _mulliganSource; private set => Set(ref _mulliganSource, value); }

    /// <summary>
    /// Where a decklist's numbers come from, not an archetype's: "By your deck, 26,946 games, data from 14.11.2026" or
    /// "By a close deck, ..."; empty for an archetype's numbers. A line of the summary's tooltip, after the source.
    /// </summary>
    public string MulliganScopeLine { get => _mulliganScopeLine; private set => Set(ref _mulliganScopeLine, value); }

    /// <summary>The summary's tooltip: average hand, full mulligan, recommended keeps, curve and synergy notes.</summary>
    public string MulliganDetails { get => _mulliganDetails; private set => Set(ref _mulliganDetails, value); }

    /// <summary>The best keeps, better than an average hand: the token is filled.</summary>
    public bool MulliganImpactGood { get => _mulliganImpactGood; private set => Set(ref _mulliganImpactGood, value); }

    /// <summary>Worse than an average hand while better keeps exist; a plus is never red.</summary>
    public bool MulliganImpactBad { get => _mulliganImpactBad; private set => Set(ref _mulliganImpactBad, value); }

    /// <summary>Click a medal: mark the card as kept or replaced; the summary follows.</summary>
    public RelayCommand ToggleMulliganCard => _toggleMulliganCard ??= new RelayCommand(p =>
    {
        if (p is int id && !_mulliganKept.Remove(id))
        {
            _mulliganKept.Add(id);
        }

        _mulliganTouched = true;

        RebuildMulligan();
    });

    private void UpdateMulligan(MulliganView? mulligan, AppSettings settings)
    {
        ShowMulligan = settings.ShowMulligan && mulligan is not null;
        MulliganRowWidth = MulliganRowGameWidth / (SurfaceScale(settings) * MedalZoom);
        // The tracker logs why the strip has or lacks numbers; only the setting is known here.
        var offBySetting = mulligan is not null && !settings.ShowMulligan;
        if (offBySetting && !_mulliganOffNoted)
        {
            Diag.Info("Mulligan panel hidden: \"Mulligan stats over your opening hand\" is off in Settings");
        }

        _mulliganOffNoted = offBySetting;
        _mulligan = mulligan;
        if (mulligan is null)
        {
            _mulliganHand = null;
            _mulliganPrint = null;
            ShowMulliganBars = false;
            return;
        }

        // A new hand starts from the recommendation. The player's clicks last for the whole hand, also when the numbers
        // arrive from another source mid-mulligan; untouched keeps follow the newest recommendation.
        var hand = string.Join(',', mulligan.Cards.Select(c => $"{c.EntityId}:{c.CardId}"));
        if (hand != _mulliganHand)
        {
            _mulliganHand = hand;
            _mulliganTouched = false;
        }

        // Without numbers there is no advice: every card starts kept.
        var recommended = mulligan.NoStats is null ? mulligan.Recommended : mulligan.Cards.Select(c => c.EntityId).ToList();
        if (!_mulliganTouched && !_mulliganKept.SetEquals(recommended))
        {
            _mulliganKept.Clear();
            _mulliganKept.UnionWith(recommended);
        }

        RebuildMulligan();
        ShowMulliganBars = ShowMulligan && MulliganCards.Count > 0;
    }

    private void RebuildMulligan()
    {
        if (_mulligan is not { } view)
        {
            return;
        }

        // Snapshots arrive every 100 ms while anything changes; rebuild the medals only when what they show changed. The
        // language is part of it: after a switch the host pushes the last snapshot again and the texts are made anew.
        var print = $"{Loc.Instance.Language}|{view.Context}|{view.Source}|{view.NoStats}|{view.BaseWinRate:0.0000}|{view.ReplaceDelta:0.0000}|{view.OpponentClass}|{view.ClassShift:0.0000}|{view.GoingFirst}|{view.SliceRank}|{view.ArenaBasis}|{view.Scope}|{view.DeckGames}|{view.DataAsOf:O}|{view.DeckDifference}|"
                    + $"{string.Join(',', _mulliganKept.Order())}|{_mulliganTouched}|"
                    + string.Join(';', view.Cards.Select(c => $"{c.EntityId}|{c.CardId}|{c.Call}|{c.Delta:0.0000}|{c.Edge:0.0000}|{c.KeepRate:0.0000}|{c.KeptDelta:0.0000}|{c.DrawnDelta:0.0000}"));
        if (print == _mulliganPrint)
        {
            return;
        }

        _mulliganPrint = print;
        var culture = CultureInfo.CurrentCulture;
        var initiative = view.GoingFirst switch { true => Loc.T("Mulligan.GoingFirst"), false => Loc.T("Mulligan.OnTheCoin"), null => null };
        if (view.NoStats is { } missing)
        {
            MulliganSummary = missing;
            MulliganImpact = string.Empty;
            MulliganSource = initiative ?? string.Empty;
            MulliganScopeLine = string.Empty;
            MulliganDetails = string.Join('\n', new[] { MulliganSource, Loc.T("Mulligan.NoNumbers") }.Where(s => s.Length > 0));
            MulliganImpactGood = MulliganImpactBad = false;
        }
        else
        {
            var impact = MulliganGuide.Evaluate(view, _mulliganKept);
            var vsAverage = impact.Expected - view.BaseWinRate;
            var vsClass = view.OpponentClass is { } opponent ? Loc.F("Mulligan.VsClass", ClassName(opponent)) : string.Empty;
            MulliganImpact = OverlayFormat.SignedPercent(vsAverage);
            MulliganSummary = Loc.F("Mulligan.Impact", MulliganImpact);
            // Archetype names come from the API in English.
            var context = string.IsNullOrEmpty(view.Context) ? view.Context : ArchetypeNames.Display(view.Context);
            // A source that already names the rank ("Hearthpulse data, Legend, 7 days") is not followed by "slice: Legend".
            var slices = view.SliceRank is { } rank && view.Source?.Contains(SliceRankName(rank), StringComparison.CurrentCultureIgnoreCase) != true
                ? Loc.F("Mulligan.SliceSource", SliceRankName(rank))
                : null;
            MulliganSource = string.Join(" · ", new[] { context, view.Source, slices, initiative }.Where(s => !string.IsNullOrEmpty(s)));
            MulliganScopeLine = ScopeLine(view, culture);
            var notes = impact.Warnings
                .Concat(impact.Synergies.Select(s => Loc.F("Mulligan.SynergyKept", s.NameA, s.NameB, Points(s.Interaction), Margin(s.Margin), s.Games)))
                .ToList();
            // The token carries the number alone, so its tooltip begins with what the number means.
            MulliganDetails = string.Join('\n', new[]
            {
                MulliganSummary,
                view.ArenaBasis is null ? string.Empty : Loc.T("Mulligan.Arena.Note"),
                MulliganSource,
                MulliganScopeLine,
                view.Scope == MulliganScope.NearDeck ? Loc.P("Mulligan.Scope.NearNote", view.DeckDifference) : string.Empty,
                Loc.F("Mulligan.AverageHand", vsClass + (initiative is null ? string.Empty : " " + initiative), view.BaseWinRate.ToString("P1", culture)),
                Loc.F("Mulligan.YourKeeps", impact.Kept, view.Cards.Count, impact.Expected.ToString("P1", culture)),
                Loc.F("Mulligan.FullMulligan", impact.FullMulligan.ToString("P1", culture), impact.Recommended.ToString("P1", culture)),
            }.Concat(notes).Append(view.HasPairData || view.ArenaBasis is not null ? string.Empty : Loc.T("Mulligan.NoPairData"))
             .Where(s => s.Length > 0));
            MulliganImpactGood = impact.Expected >= impact.Recommended - OverlayFormat.HalfStep && vsAverage > OverlayFormat.HalfStep;
            MulliganImpactBad = impact.Expected < impact.Recommended - 0.005 && vsAverage < -OverlayFormat.HalfStep;
        }

        if (view.NoStats is not null)
        {
            Sync(ref _mulliganCards, nameof(MulliganCards), []);
            return;
        }

        // The tooltip stays short: the call in words, what the medal's number and letter mean, the win rate with the card,
        // who keeps it, and only the notes that change the decision. The coin and class shifts are already inside the numbers.
        var tiers = Loc.F("Overlay.Tier.Mulligan", [.. MulliganGuide.TierPoints.Select(t => (object)Points(t.Points / 100))]);
        Sync(ref _mulliganCards, nameof(MulliganCards), view.Cards.Select(c =>
        {
            var kept = _mulliganKept.Contains(c.EntityId);
            var synergy = view.Synergies.FirstOrDefault(s => s.EntityA == c.EntityId || s.EntityB == c.EntityId);
            var call = c.Call switch
            {
                MulliganCall.Keep => Loc.T("Mulligan.Call.Keep"),
                MulliganCall.Mulligan => Loc.T("Mulligan.Call.Replace"),
                _ => Loc.T("Mulligan.Call.NoData"),
            };
            var lines = new List<string> { $"{c.Name} · {call}" };
            if (c.WinRate is { } rate && c.Delta is not null)
            {
                if (c.Edge is { } edge)
                {
                    lines.Add(Loc.F("Mulligan.EdgeLine", Points(edge)));
                    lines.Add(tiers);
                }

                if (view.ArenaBasis is { } basis)
                {
                    lines.Add(Loc.P("Mulligan.Arena.CardWinRate", c.Sample, rate.ToString("P1", culture), view.CardBaseline.ToString("P1", culture),
                        Loc.T("Mulligan.Arena.Basis." + basis)));
                }
                else
                {
                    // A deck's slice has no per-card counts (its sample is the deck's games, on the source line).
                    lines.Add(view.Scope == MulliganScope.Archetype
                        ? Loc.P("Mulligan.CardWinRate", c.Sample, rate.ToString("P1", culture), view.CardBaseline.ToString("P1", culture))
                        : Loc.F("Mulligan.Deck.CardWinRate", rate.ToString("P1", culture), view.CardBaseline.ToString("P1", culture)));
                    if (c.KeepRate is { } keepRate)
                    {
                        lines.Add(Loc.F("Mulligan.KeptBy", keepRate.ToString("P0", culture)));
                    }
                }
            }
            else
            {
                lines.Add(Loc.T("Mulligan.NotEnoughGames"));
            }

            if (MulliganGuide.IsLate(c))
            {
                lines.Add(Loc.F("Mulligan.LateCard", c.ExpectedTurn.ToString("0", culture)));
            }

            if (c.PickTier is { } pickTier)
            {
                lines.Add(Loc.F("Mulligan.Arena.Pick", pickTier, c.PickScore?.ToString("0", culture)));
            }

            if (c.Copy > 1)
            {
                lines.Add(Loc.T("Mulligan.SecondCopy"));
            }

            if (synergy is not null)
            {
                lines.Add(Loc.F("Mulligan.SynergyWith", synergy.EntityA == c.EntityId ? synergy.NameB : synergy.NameA, Points(synergy.Interaction), Margin(synergy.Margin), synergy.Games));
            }

            lines.Add(kept ? Loc.T("Mulligan.ClickToReplace") : Loc.T("Mulligan.ClickToKeep"));
            return new MulliganPlate(
                c.EntityId,
                c.Name,
                MulliganGuide.TierOf(view, c) ?? string.Empty,
                c.Edge is { } shown ? Points(shown) : string.Empty,
                c.Call == MulliganCall.Keep,
                kept,
                !_mulliganTouched ? PlayerMark.None : kept ? PlayerMark.Kept : PlayerMark.Replaced,
                string.Join('\n', lines));
        }).ToList());
    }

    /// <summary>
    /// "By your deck, N games, data from <date>" for a decklist's numbers (the date in the player's local day and
    /// culture); empty for an archetype's.
    /// </summary>
    internal static string ScopeLine(MulliganView view, CultureInfo culture)
    {
        if (view.Scope == MulliganScope.Archetype || view.DeckGames is not { } games)
        {
            return string.Empty;
        }

        var own = view.Scope == MulliganScope.Deck;
        return view.DataAsOf is { } asOf
            ? Loc.P(own ? "Mulligan.Scope.Deck" : "Mulligan.Scope.NearDeck", games, DateTime.SpecifyKind(asOf, DateTimeKind.Utc).ToLocalTime().ToString("d", culture))
            : Loc.P(own ? "Mulligan.Scope.DeckNoDate" : "Mulligan.Scope.NearDeckNoDate", games);
    }

    /// <summary>The rank of a slice as the player reads it: Legend, all ranks, or the mulligan filter's rank (plan 2.4).</summary>
    internal static string SliceRankName(string rank) => MulliganGuide.FilterRankOf(rank) switch
    {
        "legend" => Loc.T("Mulligan.Slice.Legend"),
        "diamond" or "top_legend" => Loc.T("Core.MulliganRankSource." + MulliganGuide.FilterRankOf(rank)),
        _ => Loc.T("Mulligan.Slice.AllRanks"),
    };

    /// <summary>A win rate difference in points: 0.023 → "+2.3".</summary>
    private static string Points(double delta) => (delta * 100).ToString("+0.0;−0.0;0.0", CultureInfo.CurrentCulture);

    /// <summary>The half-width of an interval in win rate points, unsigned ("1.4").</summary>
    private static string Margin(double margin) => (margin * 100).ToString("0.0", CultureInfo.CurrentCulture);
}

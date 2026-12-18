#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core.Replay;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>
/// The "Rounds" tab: each Battlegrounds round with the fight saved for its turn, if any; and the link both ways with the
/// Replay tab ("Show in replay" on a fight, the fight's badge above the replay during its combat).
/// </summary>
public sealed partial class MatchViewModel
{
    private RoundFightViewModel? _replayFight;
    private RelayCommand? _openFightInRounds;

    /// <summary>The Battlegrounds rounds, each with its fight once <see cref="SetFights"/> found the game's saved ones.</summary>
    public IReadOnlyList<MatchRoundItem> Rounds
    {
        get => _rounds;
        private set
        {
            // A fight still simulating for the rounds being replaced stops: only the shown game's work runs.
            foreach (var old in _rounds)
            {
                old.Fight?.Cancel();
            }

            Set(ref _rounds, value);
            MoveFightBadge();
        }
    }

    /// <summary>
    /// Puts the game's saved fights (<see cref="MatchFights.Load"/>, read off the UI thread) beside the rounds of their
    /// turns; a round without one keeps none.
    /// </summary>
    internal void SetFights(IReadOnlyList<RoundFight> fights, Core.Cards.CardDb cards, BackgroundWork background)
    {
        if (fights.Count == 0 || _page is not { } page)
        {
            return;
        }

        var byTurn = fights.GroupBy(f => f.Turn).ToDictionary(g => g.Key, g => g.Last());
        Rounds = page.Rounds
            .Select(r => new MatchRoundItem(r, byTurn.TryGetValue(r.Turn, out var fight) ? Linked(new RoundFightViewModel(fight, cards, background)) : null))
            .ToList();

        RoundFightViewModel Linked(RoundFightViewModel vm)
        {
            vm.LinkReplay(page.CombatFrame(vm.Turn), page.HasBattlegroundsSteps, ShowFightInReplay);
            return vm;
        }
    }

    /// <summary>
    /// The saved fight of the combat on the Replay tab's step (the table's, or the 3D board's when it is shown): its badge
    /// sits by the tabs. Null outside a combat, on another tab, or when the game kept no fight for that turn.
    /// </summary>
    public RoundFightViewModel? ReplayFight
    {
        get => _replayFight;
        private set
        {
            if (Set(ref _replayFight, value))
            {
                Raise(nameof(ShowFightBadge));
            }
        }
    }

    public bool ShowFightBadge => _replayFight is not null;

    /// <summary>The badge's click: the Rounds tab with this fight outlined and brought into view.</summary>
    public RelayCommand OpenFightInRounds => _openFightInRounds ??= new RelayCommand(() =>
    {
        if (_replayFight is { } fight)
        {
            OpenInRounds(fight);
        }
    });

    /// <summary>
    /// The round the badge opened: the view brings it into view each time this is raised (the same round again too). A
    /// property, not an event, so the view listens through the weak handler it has for the rest of the page.
    /// </summary>
    public MatchRoundItem? RequestedRound { get; private set; }

    /// <summary>"Show in replay": the Replay tab at the first step of the fight's combat, on the table and on the 3D board.</summary>
    private void ShowFightInReplay(RoundFightViewModel fight)
    {
        if (fight.ReplayFrame < 0 || !HasBattlegroundsSteps)
        {
            return;
        }

        Frame = fight.ReplayFrame;
        Tab = "Replay";
        // The board shares the table's step (docs/replay-3d.md): it is sent there, through its own step numbers.
        if (ShowInline3D && Inline3D is { } board)
        {
            board.GoTo(BoardStep(Frame));
        }

        MoveFightBadge();
    }

    private void OpenInRounds(RoundFightViewModel fight)
    {
        foreach (var round in _rounds)
        {
            if (round.Fight is { } other)
            {
                other.Focused = ReferenceEquals(other, fight);
            }
        }

        Tab = "Rounds";
        RequestedRound = _rounds.FirstOrDefault(r => ReferenceEquals(r.Fight, fight));
        Raise(nameof(RequestedRound));
    }

    /// <summary>Finds the badge's fight for the step on screen: on every step, tab change, board step and new rounds.</summary>
    private void MoveFightBadge()
    {
        // The board's step: the one asked for until its page tells one (CurrentStep).
        var frame = ShowInline3D && Inline3D is { } board ? TableStep(board.CurrentStep) : _frame;
        var turn = ShowReplay && _page is { HasBattlegroundsSteps: true } page ? page.CombatTurnAt(frame) : -1;
        ReplayFight = turn < 0 ? null : _rounds.FirstOrDefault(r => r.Fight?.Turn == turn)?.Fight;
    }
}

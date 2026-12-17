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

/// <summary>The "Rounds" tab: each Battlegrounds round with the fight saved for its turn, if any.</summary>
public sealed partial class MatchViewModel
{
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
        }
    }

    /// <summary>
    /// Puts the game's saved fights (<see cref="MatchFights.Load"/>, read off the UI thread) beside the rounds of their
    /// turns; a round without one keeps none.
    /// </summary>
    internal void SetFights(IReadOnlyList<RoundFight> fights, Core.Cards.CardDb cards, BackgroundWork background)
    {
        if (fights.Count == 0 || _page is null)
        {
            return;
        }

        var byTurn = fights.GroupBy(f => f.Turn).ToDictionary(g => g.Key, g => g.Last());
        Rounds = _page.Rounds
            .Select(r => new MatchRoundItem(r, byTurn.TryGetValue(r.Turn, out var fight) ? new RoundFightViewModel(fight, cards, background) : null))
            .ToList();
    }
}

namespace Hearthpulse.Core.Tracking;

/// <summary>The letter of an offered card: how much keeping it is worth against replacing it.</summary>
public static partial class MulliganGuide
{
    /// <summary>
    /// The least a letter asks, in win rate points of <see cref="MulliganCardStat.Edge"/>; less than C's is D. On the
    /// archetypes of <c>Fixtures/Mulligan</c> about 1 offer in 100 is S, 6 A, 16 B, 52 C and 25 D: C is a card that hardly
    /// moves the hand either way, so a kept C and a replaced C are both close calls.
    /// </summary>
    public static readonly IReadOnlyList<(string Tier, double Points)> TierPoints = [("S", 8), ("A", 5), ("B", 1.5), ("C", -1.5)];

    /// <summary>The letter of an edge, read from the number the player sees (points, one decimal); null without one.</summary>
    public static string? TierOf(double? edge)
    {
        if (edge is not { } value)
        {
            return null;
        }

        var points = Math.Round(value * 100, 1, MidpointRounding.AwayFromZero);
        foreach (var (tier, least) in TierPoints)
        {
            if (points >= least)
            {
                return tier;
            }
        }

        return "D";
    }

    /// <summary>
    /// The letter of one offered card. A second copy has no number of its own (<see cref="MulliganCardStat.Copy"/>): it
    /// is the same card, so it takes the first copy's letter, and only the call tells them apart.
    /// </summary>
    public static string? TierOf(MulliganView view, MulliganCardStat card) =>
        TierOf(card.Edge ?? (card.Copy > 1 && card.Delta is not null
            ? view.Cards.FirstOrDefault(c => c.Copy == 1 && c.CardId == card.CardId)?.Edge
            : null));
}

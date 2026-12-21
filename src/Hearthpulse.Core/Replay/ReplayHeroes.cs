using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Core.Replay;

/// <summary>Old rows and file summaries kept the last heroes. The first PLAY events still identify each side.</summary>
internal static class ReplayHeroes
{
    internal static (string? Local, string? Opponent) Opening(IReadOnlyList<string> events)
    {
        string? local = null;
        string? opponent = null;
        foreach (var line in events)
        {
            if (line.StartsWith("E ", StringComparison.Ordinal) && line.Contains(" HERO", StringComparison.Ordinal)
                && line.Split(' ', 8) is ["E", _, var side, "PLAY", _, var id, "HERO", ..] && id != "-")
            {
                if (side == "L") local ??= id;
                if (side == "O") opponent ??= id;
                if (local is not null && opponent is not null) break;
            }
        }

        return (local, opponent);
    }

    internal static GameRecord Restore(GameRecord game, IReadOnlyList<string> events, CardDb cards)
    {
        if (game.IsBattlegrounds) return game;

        var (local, opponent) = Opening(events);
        var hero = Skin(local, game.HeroCardId);
        var other = Skin(opponent, game.OpponentHeroCardId);
        return game with
        {
            HeroCardId = hero,
            PlayerClass = GameRecords.ClassOfHero(hero, cards) ?? game.PlayerClass,
            OpponentHeroCardId = other,
            OpponentClass = GameRecords.ClassOfHero(other, cards) ?? game.OpponentClass,
        };

        // A log that starts after a transformation can itself begin with a hero card.
        string Skin(string? first, string recorded)
        {
            if (first?.StartsWith("HERO_", StringComparison.Ordinal) == true) return first;
            if (recorded.StartsWith("HERO_", StringComparison.Ordinal)) return recorded;
            return cards.Get(recorded) is { Type: "HERO", Collectible: true } ? string.Empty : recorded;
        }
    }
}

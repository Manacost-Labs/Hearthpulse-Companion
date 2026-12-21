using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Core.Battlegrounds;

/// <summary>Frame decorations, status layers and ability icons on a board minion.</summary>
[Flags]
public enum FaceMarks
{
    None = 0,
    Taunt = 1 << 0,
    DivineShield = 1 << 1,
    Windfury = 1 << 2,
    MegaWindfury = 1 << 3,   // when set, Windfury is not
    Reborn = 1 << 4,
    Poisonous = 1 << 5,
    Venomous = 1 << 6,       // when Poisonous is set, Venomous is not
    Stealth = 1 << 7,
    Deathrattle = 1 << 8,
    Legendary = 1 << 9,
    Frozen = 1 << 10,
    Immune = 1 << 11,
    Silenced = 1 << 12,
    Elusive = 1 << 13,
    Trigger = 1 << 14,
}

/// <summary>How a stat number is coloured: as printed, above the card's base, or damaged (health only).</summary>
public enum StatTone { Plain, Buffed, Damaged }

/// <summary>A minion as its board token draws it.</summary>
public sealed record MinionFace(string CardId, int Attack, int Health, bool Golden) : IImmutableView
{
    public static MinionFace None { get; } = new(string.Empty, 0, 0, false);

    public bool Shown => CardId.Length > 0;

    /// <summary>The card's printed attack; -1 when the card is not in CardDb.</summary>
    public int BaseAttack { get; init; } = -1;

    /// <summary>The card's printed health; -1 when the card is not in CardDb.</summary>
    public int BaseHealth { get; init; } = -1;

    public bool Damaged { get; init; }

    public FaceMarks Marks { get; init; }

    /// <summary>Tavern tier on the token's shield, 0 for none.</summary>
    public int Tier { get; init; }

    public bool Has(FaceMarks mark) => (Marks & mark) == mark;

    /// <summary>Names for decorations beyond the original eight Battlegrounds keyword icons.</summary>
    public IEnumerable<string> Decorations()
    {
        if (Has(FaceMarks.Legendary)) yield return Loc.T("CollectionPage.Rarity.LEGENDARY");
        if (Has(FaceMarks.Frozen)) yield return Loc.T("Match.Keyword.FROZEN");
        if (Has(FaceMarks.Immune)) yield return Loc.T("Match.Keyword.IMMUNE");
        if (Has(FaceMarks.Silenced)) yield return Loc.T("Match.Keyword.SILENCED");
        if (Has(FaceMarks.Elusive)) yield return Loc.T("Pool.Mechanic.ELUSIVE");
        if (Has(FaceMarks.Trigger)) yield return Loc.T("Match.Keyword.TRIGGER_VISUAL");
        if (Has(FaceMarks.Deathrattle)) yield return Loc.T("Match.Keyword.DEATHRATTLE");
    }

    public StatTone AttackTone => BaseAttack >= 0 && Attack > BaseAttack ? StatTone.Buffed : StatTone.Plain;

    public StatTone HealthTone => Damaged ? StatTone.Damaged
        : BaseHealth >= 0 && Health > BaseHealth ? StatTone.Buffed : StatTone.Plain;
}

public static class MinionFaces
{
    /// <summary>
    /// Base stats, rarity and printed abilities from <paramref name="cards"/>, added to <paramref name="marks"/>. A golden
    /// minion under its normal card's id is measured against the golden card (its BattlegroundsPremiumDbfId), or twice
    /// the normal card's stats when that card is not in <paramref name="cards"/>; a card missing from it has no base.
    /// </summary>
    public static MinionFace Build(CardDb cards, string cardId, int attack, int health, bool golden,
        FaceMarks marks, bool damaged = false, int tier = 0)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var card = cards.Get(cardId);
        var (baseAttack, baseHealth) = card switch
        {
            null => (-1, -1),
            { BattlegroundsPremiumDbfId: > 0 } when golden => cards.Get(card.BattlegroundsPremiumDbfId) is { } premium
                ? (premium.Attack, premium.Health)
                : (card.Attack * 2, card.Health * 2),
            _ => (card.Attack, card.Health),
        };
        if (card?.IsLegendary == true)
        {
            marks |= FaceMarks.Legendary;
        }

        // Do not restore printed abilities after silence. Explicit effects granted afterwards still count.
        if (card is not null && (marks & FaceMarks.Silenced) == 0)
        {
            foreach (var mechanic in card.Mechanics)
            {
                marks |= mechanic switch
                {
                    "DEATHRATTLE" => FaceMarks.Deathrattle,
                    "TRIGGER_VISUAL" => FaceMarks.Trigger,
                    "ELUSIVE" => FaceMarks.Elusive,
                    "IMMUNE" => FaceMarks.Immune,
                    _ => FaceMarks.None,
                };
            }
        }

        return new MinionFace(cardId, attack, health, golden)
        {
            BaseAttack = baseAttack,
            BaseHealth = baseHealth,
            Damaged = damaged,
            Marks = Exclusive(marks),
            Tier = tier,
        };
    }

    private static readonly (FaceMarks Mark, string Tag)[] MarkTags =
    [
        (FaceMarks.Taunt, "TAUNT"),
        (FaceMarks.DivineShield, "DIVINE_SHIELD"),
        (FaceMarks.Windfury, "WINDFURY"),
        (FaceMarks.MegaWindfury, "MEGA_WINDFURY"),
        (FaceMarks.Reborn, "REBORN"),
        (FaceMarks.Poisonous, "POISONOUS"),
        (FaceMarks.Venomous, "VENOMOUS"),
        (FaceMarks.Stealth, "STEALTH"),
        (FaceMarks.Frozen, "FROZEN"),
        (FaceMarks.Immune, "IMMUNE"),
        (FaceMarks.Silenced, "SILENCED"),
        (FaceMarks.Elusive, "ELUSIVE"),
        (FaceMarks.Trigger, "TRIGGER_VISUAL"),
    ];

    private static readonly Dictionary<string, FaceMarks> TagToMark = MarkTags.ToDictionary(x => x.Tag, x => x.Mark, StringComparer.Ordinal);

    /// <summary>Recorded status tags to marks; unknown names ignored.</summary>
    public static FaceMarks MarksOf(IEnumerable<string> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);
        var marks = FaceMarks.None;
        foreach (var tag in tags)
        {
            if (TagToMark.TryGetValue(tag, out var mark))
            {
                marks |= mark;
            }
        }

        return Exclusive(marks);
    }

    /// <summary>Supported <see cref="FaceMarks"/> as <see cref="GameTag"/> names.</summary>
    public static IReadOnlyList<string> TagsOf(FaceMarks marks)
    {
        marks = Exclusive(marks);
        if (marks == FaceMarks.None)
        {
            return [];
        }

        var tags = new List<string>(4);
        foreach (var (mark, tag) in MarkTags)
        {
            if ((marks & mark) == mark)
            {
                tags.Add(tag);
            }
        }

        return tags;
    }

    // The game shows one wind and one poison: Mega-Windfury over Windfury, Poisonous over Venomous.
    private static FaceMarks Exclusive(FaceMarks marks)
    {
        if ((marks & FaceMarks.MegaWindfury) != 0)
        {
            marks &= ~FaceMarks.Windfury;
        }

        if ((marks & FaceMarks.Poisonous) != 0)
        {
            marks &= ~FaceMarks.Venomous;
        }

        return marks;
    }
}

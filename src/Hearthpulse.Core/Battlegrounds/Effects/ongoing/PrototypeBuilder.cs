using Hearthpulse.Core.Battlegrounds.Effects.Player;

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// Prototype Builder (BG37_018, 2/6 Mech): "Once you have space each combat, summon an Ancestral Automaton. Give it this
/// minion's Bonus Keywords." Golden: "a Golden Ancestral Automaton".
/// </summary>
/// <remarks>
/// With space before the first attack, the Automaton is already on the captured board. Otherwise a surviving
/// Builder summons it at the end of the first death phase that leaves room after Reborn, with its current Bonus
/// Keywords. Power.log 02.12 L1226743: Builder at 5, Automaton at 6. The capture keeps a creator's card id only,
/// so if a Builder has already summoned, we assume none of the starting Builders owe an Automaton.
/// </remarks>
[CardEffect(Id)]
internal sealed class PrototypeBuilder : CombatEffect
{
    public const string Id = "BG37_018";

    public override string? CapturedInput => AncestralAutomaton.CapturedCount;

    public override bool LacksOpponentInput(SimSide side) => AncestralAutomaton.CountHidden(side);

    public override void OnFightStart(Fight fight, Unit self)
    {
        var info = self.Side.Info;
        if (!self.Side.IsFull || PlayerCards.AnyCreatedBy(info, Id) || PlayerCards.AnyCreatedBy(info, Id + "_G"))
        {
            return;
        }

        AwaitSpace(self);
    }

    // A new Builder is a new source even if the original already fired. On 05.12 14:36 #9 the Builder
    // summoned #8817, died and came back via Reborn as #8846, then summoned #8847 (events 83–86).
    public override void OnSummoned(Fight fight, Unit self) => AwaitSpace(self);

    private static void AwaitSpace(Unit builder)
    {
        var holder = PlayerEffects.Attach(builder.Side, Id, PendingAutomaton.Instance);
        UnitState<PendingAutomaton.State>.Of(holder).Builder = builder;
    }
}

/// <summary>Queue with the other "once you have space" summons in registration order, including Diremuck Forager.</summary>
internal sealed class PendingAutomaton : CombatEffect
{
    public static readonly PendingAutomaton Instance = new();

    public sealed class State
    {
        public Unit? Builder;
    }

    public override void AfterDeathPhase(Fight fight, Unit self)
    {
        var state = UnitState<State>.Of(self);
        // On 20.12 #2/9 the golden Builder summoned at L363723. The second died at L364167
        // without ever summoning, just like the Reborn Builder in the 08.12 20:10 capture #7.
        if (state.Builder is not { IsAlive: true } builder || self.Side.IsFull)
        {
            return;
        }

        state.Builder = null;
        var keywords = BonusKeywords.Of(builder);
        var automaton = fight.Summon(self.Side, AncestralAutomaton.Make(self.Side, builder.Golden, PrototypeBuilder.Id), SpaceSummon.RightOf(builder, self.Side));
        if (automaton is not null && keywords != Keyword.None)
        {
            fight.GiveKeywords(automaton, keywords);
        }
    }
}

/// <summary>Where a "Once you have space" summon of a minion goes (Power.log 2026-12-02).</summary>
internal static class SpaceSummon
{
    /// <summary>Right of <paramref name="source"/> while it stands on the board; else the right end of <paramref name="side"/>.</summary>
    public static int RightOf(Unit? source, Side side) => source is { IsOnBoard: true } ? source.Position + 1 : side.Count;
}

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// N'Zoth (BGFYM_009), the Deity of season 15: "Deity (3), Taunt. Deathrattle: Return to sleep. Reawakens after 3 friendly
/// Aberrations die (except Deities)." Golden: the same text.
/// </summary>
/// <remarks>
/// Awakens like the other Deities (<see cref="DeityEffect"/>) after 3 Aberration deaths, a Taunt minion with the sleeping
/// Deity's stats in the slot of the Aberration that died last. Its Deathrattle puts it back to sleep: the holder counts
/// again from 0 and summons it once more after the next 3 Aberration deaths of the same combat, with the sleeping Deity's
/// stats of then. Power.log 15.12 15:06 #4/8: "Give your Deity" twice while awake raises the player's tags from 71/36
/// to 75/38 (L1467521, L1467552). After two more buffs the next copy is 79/40 (L1468711). Awakened before the capture, it is
/// the minion on the board; died during Start of Combat (in the capture's deaths), it counts the next 3 Aberration deaths
/// from 0 (assumption: deaths of Start of Combat after it are not counted). Aberrations that die together with it (in the
/// same death phase) do not count towards the next awakening: Power.log 2026-12-15 12:24, Underrot Infestor #12377 and
/// N'Zoth #12786 die to one attack (L218845, L218889), and N'Zoth comes back only after three later Aberration deaths
/// (#12776, #12788, #12383; summoned as #12807 at L219685). No log of 2026-12-02 has N'Zoth (the lobbies had
/// Y'Shaarj): the rest follows the text and the other Deities' rules.
/// </remarks>
[CardEffect(Deity.NZothId)]
internal sealed class NZoth : DeityEffect
{
    public const int DeathsToReawaken = 3;

    protected override CardMechanic Mechanics => CardMechanic.Deathrattle;

    protected override int DeathsToAwaken => DeathsToReawaken;

    protected override Keyword Keywords => Keyword.Taunt;

    protected override bool Reawakens => true;

    public override void Deathrattle(Fight fight, Unit self)
    {
        if (self.IsExtra || self.IsOnBoard || Deity.Holder(self.Side) is not { } holder)
        {
            return;
        }

        holder.Counter = 0;
        holder.Counter2 = Deity.FallingAsleep;
        if (fight.Tracing) fight.Trace($"{(self.Side.IsOpponent ? "their" : "our")} N'Zoth returns to sleep");
    }
}

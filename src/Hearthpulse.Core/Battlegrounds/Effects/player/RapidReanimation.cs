namespace Hearthpulse.Core.Battlegrounds.Effects.Player;

/// <summary>
/// Rapid Reanimation (BG25_HERO_103p, Teron Gorefiend): "Choose a friendly minion. Start of Combat: Destroy it. Once you
/// have space, resummon an exact copy."
/// <para>
/// The destroy (and its deathrattle) resolved before the capture. The destroyed minion frees a slot, so the copy usually
/// comes back during Start of Combat too and is already on the captured board: nothing is owed. It is owed only when the
/// board is full at capture (deathrattle summons took the slot), the capture remembered the destroyed minion
/// (<see cref="SimSide.RemovedByExtras"/>, its state when it left the board) and no captured minion was created by the hero
/// power. Then the exact copy (stats, keywords and enchantments it had: the capture keeps the removed minion's
/// enchantments) comes once, after the first attack sequence that leaves room (after Reborn and Windfury), one slot
/// right of the one the destroyed minion stood in (<see cref="SimMinion.RemovedFromSlot"/>), or at the right end when the
/// board is shorter or the slot is unknown (an older capture).
/// </para>
/// <para>
/// Power.log 2026-12-02: the destroy is in the hero power's TRIGGER block at Start of Combat (L1003534, the copy made then
/// and kept aside), the late copy in another TRIGGER block of the power after a death phase (L1004058). Where it goes,
/// three cases, each one slot right of the destroyed minion's: 2026-12-02 slot 1, copy at 2 (left of the Reborn copy
/// that took slot 2 at L1003917); 2026-12-14 22:05 Timewarped Caretaker #12109 slot 1 (L469685), copy #12590 at 2
/// (L470633) although the freed slot was the right end; #19851 slot 2 (L626696), copy #20276 at 3 (L632219). Why one to
/// the right is not known. On 15.12 15:06 #4/13, the first Windfury swing freed a slot at L1685124, the second
/// attacked at L1685424, and the Taunt copy only came at L1685523. Both sides see the destroyed minion.
/// </para>
/// </summary>
[CardEffect(Id)]
internal sealed class RapidReanimation : CombatEffect
{
    public const string Id = "BG25_HERO_103p";

    public override string CapturedInput => "существо, уничтоженное силой в начале боя (SimSide.RemovedByExtras)";

    internal static SimMinion? Pending(SimSide side) =>
        side.Minions.Count >= Side.MaxMinions ? PlayerCards.Owed(side, Id)?[0] : null;

    // Counter: 1 = the copy is still owed.
    public override void OnFightStart(Fight fight, Unit self) => self.Counter = Pending(self.Side.Info) is not null ? 1 : 0;

    public override void AfterAttackSequence(Fight fight, Unit self)
    {
        if (self.Counter == 0 || self.Side.IsFull || PlayerCards.Owed(self.Side.Info, self.CardId) is not { } removed)
        {
            return;
        }

        self.Counter = 0;
        if (fight.Tracing) fight.Trace($"{(self.Side.IsOpponent ? "their" : "our")} Rapid Reanimation resummons {removed[0].CardId}");
        var slot = removed[0].RemovedFromSlot;
        fight.Summon(self.Side, PlayerCards.CopyOf(removed[0], self.CardId), slot > 0 ? Math.Min(slot, self.Side.Count) : self.Side.Count);
    }
}

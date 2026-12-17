namespace Hearthpulse.Core.Battlegrounds.Effects.Attack;

/// <summary>
/// "This plays a Blood Gem on X": a Blood Gem (BG20_GEM, "Give a minion +{0}/+{1}", printed +1/+1) played by a minion
/// in combat, using the owner's Blood Gem value.
/// </summary>
/// <remarks>
/// Assumptions (unverified against a real Power.log):
/// <list type="bullet">
/// <item>The player tags <c>BACON_BLOODGEMBUFFATKVALUE</c> / <c>BACON_BLOODGEMBUFFHEALTHVALUE</c> hold the bonus on top of the
/// printed +1/+1 (a gem gives +(1 + bonus)/+(1 + bonus)). The opponent's player entity may not carry them; a missing tag
/// reads as 0, so the opponent's gems default to +1/+1.</item>
/// <item>Each gem is played on its own (<see cref="Fight.PlayBloodGem"/> per gem), so "whenever a Blood Gem is played on
/// this" (Geomagus Roogug) reacts to each. A gem a minion plays is not a spell cast (real-log evidence there).</item>
/// </list>
/// </remarks>
internal static class BloodGems
{
    public const string AttackTag = "BACON_BLOODGEMBUFFATKVALUE";
    public const string HealthTag = "BACON_BLOODGEMBUFFHEALTHVALUE";

    /// <summary>Stats one Blood Gem of this player gives.</summary>
    public static (int Attack, int Health) Value(Side side) =>
        (1 + Math.Max(0, side.Counter(AttackTag)), 1 + Math.Max(0, side.Counter(HealthTag)));

    /// <summary>Plays <paramref name="count"/> Blood Gems of <paramref name="owner"/>'s player on <paramref name="target"/>.</summary>
    public static void Play(Fight fight, Unit owner, Unit target, int count)
    {
        var (attack, health) = Value(owner.Side);
        for (var i = 0; i < count && target.IsOnBoard; i++)
        {
            fight.PlayBloodGem(owner, target, attack, health);
        }
    }

    /// <summary>
    /// "This plays <paramref name="count"/> Blood Gems on all your …": one gem on each of <paramref name="targets"/> left to
    /// right, then the next round, <paramref name="count"/> rounds, not all of one minion's gems before the next. Power.log
    /// 2026-12-15 15:06 (Three Lil' Quilboar), 2026-12-16 22:43 (Timewarped Lil' Quilboar, Bloodsnout Warlord), the capture of
    /// 2026-12-08 21:43 (Timewarped Bonker, 2 gems) and 2026-12-15 00:32 (Voidtouched Geopriestess, 2 gems, L1272716): each
    /// round's gems go 1, 2, 3 … by position, and a Geomagus Roogug in the row plays its own gem as soon as it gets one.
    /// </summary>
    public static void PlayOnAll(Fight fight, Unit owner, List<Unit> targets, int count)
    {
        for (var round = 0; round < count; round++)
        {
            var (attack, health) = Value(owner.Side);
            foreach (var target in targets)
            {
                if (target.IsOnBoard)
                {
                    fight.PlayBloodGem(owner, target, attack, health);
                }
            }
        }
    }
}

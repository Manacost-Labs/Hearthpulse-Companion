namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// The Deity (C'Thun, Y'Shaarj, N'Zoth): every lobby has one, and each player has a sleeping copy of it with its own stats.
/// After X friendly Aberrations died in a combat ("Deity (X)": 4, N'Zoth 3) it awakens (is summoned) in that combat.
/// <para>
/// Model, from the card texts and the research notes (log tags unverified, see the assumptions in the commit message):
/// </para>
/// <list type="bullet">
/// <item>The lobby's Deity card id comes in <see cref="SimSide.Extras"/> (the tracker adds it from BACON_GLOBAL_OLD_GOD_DBID);
/// its registered effect becomes an off-board "sleeping" holder, see <see cref="DeityEffect"/>.</item>
/// <item>The sleeping Deity's stats are the player's tags BACON_OLD_GOD_ATTACK / BACON_OLD_GOD_HEALTH (read as the Deity's
/// total stats; the printed 1/1 when a tag is missing, as for the opponent's dummy player). "Give your Deity +X/+Y" adds
/// to them in <see cref="Side.Counter"/> and also buffs the awakened minion while it is on the board.</item>
/// </list>
/// </summary>
internal static class Deity
{
    public const string AttackTag = "BACON_OLD_GOD_ATTACK";
    public const string HealthTag = "BACON_OLD_GOD_HEALTH";

    // Power.log prints a tag it has no name for as its number (4914 / 4915 in the research notes).
    private const string AttackTagNumber = "4914";
    private const string HealthTagNumber = "4915";

    /// <summary>Friendly Aberrations that must die in one combat to awaken C'Thun or Y'Shaarj ("Deity (4)").</summary>
    public const int AberrationDeathsToAwaken = 4;

    /// <summary>The holder's <see cref="Unit.Counter2"/>: not awakened yet this combat.</summary>
    public const int Asleep = 0;

    /// <summary>The holder's <see cref="Unit.Counter2"/>: the Deity is on the board (awakened this combat).</summary>
    public const int Awake = 1;

    /// <summary>The holder's <see cref="Unit.Counter2"/>: N'Zoth went back to sleep and counts the next X deaths again.</summary>
    public const int AsleepAgain = 2;

    /// <summary>
    /// The holder's <see cref="Unit.Counter2"/>: N'Zoth's Deathrattle put it back to sleep in the death phase that is still
    /// running; the minions that died together with it do not count (it becomes <see cref="AsleepAgain"/> at the phase's end).
    /// </summary>
    public const int FallingAsleep = 3;

    /// <summary>The global card is named in the log, but neither player has its objective.</summary>
    public const int Inactive = 4;

    // BACON_GLOBAL_OLD_GOD_DBID is present even in lobbies without Aberrations. In 10 of the 19 games
    // of 14–16.12 the objective and the local player's stats were absent together throughout the game.
    // Require two identified players with the same global card. Older or partial inputs retain the fallback.
    public static bool InactiveInLobby(SimSide ours, SimSide theirs, string cardId) =>
        ours.PlayerId > 0 && theirs.PlayerId > 0 && ours.PlayerId != theirs.PlayerId
        && ours.DeityAwakening is null && theirs.DeityAwakening is null
        && ((ours.LobbyTribes | theirs.LobbyTribes) & Tribe.Aberration) == 0
        && !ours.Tags.ContainsKey(AttackTag) && !ours.Tags.ContainsKey(HealthTag)
        && !ours.Tags.ContainsKey(AttackTagNumber) && !ours.Tags.ContainsKey(HealthTagNumber)
        && ours.Extras.Contains(cardId) && theirs.Extras.Contains(cardId);

    /// <summary>N'Zoth (season 15 Deity), kept here rather than in <see cref="Tokens"/>.</summary>
    public const string NZothId = "BGFYM_009";

    public static bool IsDeity(string cardId) => cardId == Tokens.CThunId || cardId == Tokens.YShaarjId || cardId == NZothId;

    /// <summary>The sleeping Deity holder of a side (an off-board extra), or null when the side has no registered Deity.</summary>
    public static Unit? Holder(Side side)
    {
        foreach (var extra in side.Extras)
        {
            if (IsDeity(extra.CardId) && extra.Counter2 != Inactive)
            {
                return extra;
            }
        }

        return null;
    }

    /// <summary>True while the awakened Deity of this combat is on the board side (not before, not after N'Zoth's return to sleep).</summary>
    public static bool IsAwake(Unit holder) => holder.Counter2 == Awake;

    /// <summary>The awakened Deity on the board, if it is alive.</summary>
    public static Unit? Awakened(Side side, Unit holder)
    {
        foreach (var unit in side.Minions)
        {
            if (unit.CardId == holder.CardId && unit.IsAlive)
            {
                return unit;
            }
        }

        return null;
    }

    /// <summary>Attack of the sleeping Deity (at least 1, its printed value).</summary>
    public static int Attack(Side side) => Math.Max(1, Read(side, AttackTag, AttackTagNumber));

    /// <summary>Health of the sleeping Deity (at least 1, its printed value).</summary>
    public static int Health(Side side) => Math.Max(1, Read(side, HealthTag, HealthTagNumber));

    /// <summary>"Give your Deity +attack/+health" improves both the player's Deity and its awakened minion.</summary>
    public static void Give(Fight fight, Side side, int attack, int health)
    {
        if (Holder(side) is not { } holder)
        {
            return;
        }

        // N'Zoth keeps these buffs across awakenings. Ordinary minion buffs and damage affect only the board copy.
        side.SetCounter(AttackTag, Attack(side) + attack);
        side.SetCounter(HealthTag, Health(side) + health);
        if (Awakened(side, holder) is { } deity)
        {
            fight.Buff(deity, attack, health);
            return;
        }

        if (fight.Tracing) fight.Trace($"{(side.IsOpponent ? "their" : "our")} Deity gets +{attack}/+{health} ({Attack(side)}/{Health(side)})");
    }

    private static int Read(Side side, string name, string number)
    {
        var value = side.Counter(name);
        return value > 0 ? value : side.Counter(number);
    }
}

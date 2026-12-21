namespace Hearthpulse.Core.Battlegrounds.Effects;

/// <summary>
/// Minions that effects summon, with their printed stats (golden versions doubled, as printed on the golden cards of
/// patch 37.0.0.255130; Aberrant Tentacle and Monkey of build 37.2.0.258741). Player-wide bonuses (e.g. "your Beetles have +X/+Y") are not included: the summoning effect
/// or the token's own effect adds them.
/// </summary>
public static class Tokens
{
    public const string BeetleId = "BG28_603t";
    public const string SkeletonId = "BG_ICC_026t";
    public const string MicrobotId = "BG_BOT_312t";
    public const string HelpingHandId = "BG25_010t";
    public const string AberrantTentacleId = "BGFYM_002t";
    public const string ForagingBatId = "BG36_200t";
    public const string SewerRatId = "BG19_010";
    public const string HalfShellId = "BG19_010t";
    public const string EternalKnightId = "BG25_008";
    public const string TastyLobsterId = "BG36_202";
    public const string DesertedGolemId = "BG29_864t";
    public const string CThunId = "BGFYM_000";
    public const string YShaarjId = "BGFYM_011";
    public const string AmalgamId = "TB_BaconShop_HP_033t";
    public const string MonkeyId = "BG37_330t";

    // The tokens below are immutable records: each one is made once and shared by every summon (a fight then allocates no
    // SimMinion for them). Declared before the methods that read them, so static initialization sets them first.
    private static readonly SimMinion s_beetle = Make(BeetleId, 2, 2, Tribe.Beast, false), s_goldenBeetle = Make(BeetleId, 2, 2, Tribe.Beast, true);
    private static readonly SimMinion s_skeleton = Make(SkeletonId, 1, 1, Tribe.Undead, false), s_goldenSkeleton = Make(SkeletonId, 1, 1, Tribe.Undead, true);
    private static readonly SimMinion s_microbot = Make(MicrobotId, 1, 1, Tribe.Mech, false), s_goldenMicrobot = Make(MicrobotId, 1, 1, Tribe.Mech, true);
    private static readonly SimMinion s_helpingHand = Make(HelpingHandId, 2, 1, Tribe.Undead, false, Keyword.Reborn), s_goldenHelpingHand = Make(HelpingHandId, 2, 1, Tribe.Undead, true, Keyword.Reborn);
    private static readonly SimMinion s_aberrantTentacle = Make(AberrantTentacleId, 1, 1, Tribe.Aberration, false), s_goldenAberrantTentacle = Make(AberrantTentacleId, 1, 1, Tribe.Aberration, true);
    private static readonly SimMinion s_foragingBat = Make(ForagingBatId, 1, 1, Tribe.Beast, false), s_goldenForagingBat = Make(ForagingBatId, 1, 1, Tribe.Beast, true);
    private static readonly SimMinion s_sewerRat = Make(SewerRatId, 3, 2, Tribe.Beast, false, mechanics: CardMechanic.Deathrattle), s_goldenSewerRat = Make(SewerRatId, 3, 2, Tribe.Beast, true, mechanics: CardMechanic.Deathrattle);
    private static readonly SimMinion s_halfShell = Make(HalfShellId, 2, 3, Tribe.Beast, false, Keyword.Taunt), s_goldenHalfShell = Make(HalfShellId, 2, 3, Tribe.Beast, true, Keyword.Taunt);
    private static readonly SimMinion s_eternalKnight = Make(EternalKnightId, 4, 2, Tribe.Undead, false), s_goldenEternalKnight = Make(EternalKnightId, 4, 2, Tribe.Undead, true);
    private static readonly SimMinion s_tastyLobster = Make(TastyLobsterId, 2, 1, Tribe.Beast, false, mechanics: CardMechanic.Deathrattle), s_goldenTastyLobster = Make(TastyLobsterId, 2, 1, Tribe.Beast, true, mechanics: CardMechanic.Deathrattle);
    private static readonly SimMinion s_amalgam = Make(AmalgamId, 2, 2, Tribe.All, false, Keyword.Venomous), s_goldenAmalgam = Make(AmalgamId, 2, 2, Tribe.All, true, Keyword.Venomous);
    private static readonly SimMinion s_monkey = Make(MonkeyId, 1, 1, Tribe.Beast, false), s_goldenMonkey = Make(MonkeyId, 1, 1, Tribe.Beast, true);

    /// <summary>2/2 Beast (golden 4/4). Buzzing Vermin, Forest Rover, Turquoise Skitterer, Ravaging Scorpid.</summary>
    public static SimMinion Beetle(bool golden = false) => golden ? s_goldenBeetle : s_beetle;

    /// <summary>1/1 Undead (golden 2/2). Harmless Bonehead, Cadaver Caretaker.</summary>
    public static SimMinion Skeleton(bool golden = false) => golden ? s_goldenSkeleton : s_skeleton;

    /// <summary>1/1 Mech (golden 2/2). Cord Puller.</summary>
    public static SimMinion Microbot(bool golden = false) => golden ? s_goldenMicrobot : s_microbot;

    /// <summary>2/1 Undead with Reborn (golden 4/2). Handless Forsaken.</summary>
    public static SimMinion HelpingHand(bool golden = false) => golden ? s_goldenHelpingHand : s_helpingHand;

    /// <summary>1/1 Aberration (golden 2/2), without Taunt since patch 37.2. Underrot Spawn, Underrot Infestor.</summary>
    public static SimMinion AberrantTentacle(bool golden = false) => golden ? s_goldenAberrantTentacle : s_aberrantTentacle;

    /// <summary>1/1 Beast (golden 2/2). Flittering Bat.</summary>
    public static SimMinion ForagingBat(bool golden = false) => golden ? s_goldenForagingBat : s_foragingBat;

    /// <summary>3/2 Beast, "Deathrattle: Summon a 2/3 Turtle with Taunt" (golden 6/4). Sewer Lord.</summary>
    public static SimMinion SewerRat(bool golden = false) => golden ? s_goldenSewerRat : s_sewerRat;

    /// <summary>2/3 Beast with Taunt (golden 4/6). Sewer Rat.</summary>
    public static SimMinion HalfShell(bool golden = false) => golden ? s_goldenHalfShell : s_halfShell;

    /// <summary>
    /// 4/2 Undead pool minion (golden 8/4) before its "+4/+2 (golden +8/+4) for each friendly Eternal Knight that died this
    /// game" bonus. Eternal Summoner, Eternal Tycoon.
    /// </summary>
    public static SimMinion EternalKnight(bool golden = false) => golden ? s_goldenEternalKnight : s_eternalKnight;

    /// <summary>2/1 Beast pool minion with a deathrattle (golden 4/2). Hoarding Hyena.</summary>
    public static SimMinion TastyLobster(bool golden = false) => golden ? s_goldenTastyLobster : s_tastyLobster;

    /// <summary>2/2 Venomous with every type (golden 4/4). The Curator.</summary>
    public static SimMinion Amalgam(bool golden = false) => golden ? s_goldenAmalgam : s_amalgam;

    /// <summary>1/1 Beast (golden 2/2, BG37_330_Gt). U'cha the Mighty summons it with its own stats.</summary>
    public static SimMinion Monkey(bool golden = false) => golden ? s_goldenMonkey : s_monkey;

    /// <summary>A summoned card. Golden doubles the stats but never the Tavern tier.</summary>
    public static SimMinion Make(string cardId, int attack, int health, Tribe tribes, bool golden = false, Keyword keywords = Keyword.None,
                                 CardMechanic mechanics = CardMechanic.None)
    {
        var factor = golden ? 2 : 1;
        // A summon can itself be a Tavern card. Every surviving Sewer Rat adds 2 damage (15.12 12:24 #5/15).
        var tier = cardId switch
        {
            SewerRatId or EternalKnightId or Ongoing.AncestralAutomaton.Id => 2,
            TastyLobsterId => 3,
            Player.FrostyGlobe.FrostlingId or Timewarped.TimewarpedNightmare.Id or Timewarped.TimewarpedReplicator.Id => 5,
            _ => 1,
        };
        return SimMinion.Create(cardId, attack * factor, health * factor, tribes, keywords, golden, mechanics) with { TechLevel = tier };
    }
}

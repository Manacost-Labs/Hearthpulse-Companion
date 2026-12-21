namespace Hearthpulse.Tests.Sim;

public sealed partial class EffectCardTextGuardTests
{
    private static (string Id, string Normal, string? Golden)[] CreationRows() =>
    [
        ("BG25_HERO_100_Buddy", "Deathrattle: Summon and get a random Undead Creation.", "Deathrattle: Summon and get 2 random Undead Creations."),
        ("BG34_Giant_590", "Deathrattle: Summon and get a random Undead Creation.", "Deathrattle: Summon and get 2 random Undead Creations."),
        ("BG_RLK_957", "Deathrattle: Give a random friendly Undead +2/+1.", null),
        ("BG26_RLK_833", "Deathrattle: Summon a 3/3 Undead Chicken.", null),
        ("BG26_RLK_824", "After you summon an Undead, give it +1 Attack.", null),
        ("BG26_GIL_513", "Deathrattle: Give your minions +1 Attack.", null),
        ("BG33_115", "Your other Undead have +1 Attack.", "Your other Undead have +2 Attack."),
        ("BG26_tt_004", "Whenever a minion dies, gain +1 Attack.", null),
        ("BG25_005", "After a friendly minion is Reborn, gain +2/+3 permanently.", "After a friendly minion is Reborn, gain +4/+6 permanently."),
        ("BG25_003", "Avenge (4): Gain Taunt and Reborn.", "Avenge (4): Gain Taunt and Reborn."),
        ("BG28_306", "Deathrattle: Give your minions +1/+1.", "Deathrattle: Give your minions +2/+2."),
        ("BG33_113", "Rally: Get a plain copy of a random enemy minion.", "Rally: Get 2 plain copies of a random enemy minion."),
        ("BG_LOE_012", "Deathrattle: Add a Coin to your hand.", null),
        ("BG33_111", "Deathrattle: Get a Haunted Carapace.", "Deathrattle: Get 2 Haunted Carapaces."),
        ("BG28_304", "Deathrattle: Give your Undead +4/+6.", "Deathrattle: Give your Undead +8/+12."),
        ("BG25_014", "Avenge (1): Gain +1/+2 permanently.", "Avenge (1): Gain +2/+4 permanently."),
        ("BG26_ICC_027", "Deathrattle: Add a random Dragon to your hand.", null),
        ("BG26_ICC_065", "Deathrattle: Add two 1/1 Skeletons to your hand.", null),
        ("BG26_LOOT_534", "Deathrattle: Add a Coin to your hand.", null),
    ];
}

using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

public sealed class CunningChameleonTests
{
    private static SimEnchantment Copy(int entity, int dbf) =>
        new(CunningChameleon.Enchantment) { ScriptData1 = entity, ScriptData2 = dbf, CreatorEntityId = 1 };

    private static SimMinion Host(params SimEnchantment[] copies) =>
        Minion(1, 1, Keyword.Taunt, "BG37_321", golden: copies.Length == 2, mechanics: CardMechanic.Deathrattle) with
        {
            EntityId = 1, HasUnsimulatedEffect = true, EnchantmentValues = copies,
            Enchantments = copies.Select(c => c.CardId).ToArray(),
        };

    [Fact]
    public void Copied_leeroy_destroys_the_chameleons_killer()
    {
        // 06.12 00:39 #7. The 19/20 Assistant survived 11 damage, then died to the copied Deathrattle.
        var leeroy = Minion(6, 2, cardId: "BG23_318") with { EntityId = 4423 };
        var result = Fight(Side(Host(Copy(4423, 90425)), leeroy), Side(Minion(19, 20)), false);
        Assert.Empty(result.Theirs);
        Assert.Equal("BG23_318", Assert.Single(result.Ours).CardId);
    }

    [Fact]
    public void Copied_ucha_uses_the_source_count_but_the_chameleons_slot()
    {
        // 06.12 00:39 #8. U'cha on the right showed 44/44 before the Beast army bonus of +2/+2.
        var ucha = Minion(6, 6, cardId: "BG37_330") with { EntityId = 6042, ScriptData1 = 44, ScriptData2 = 44 };
        var result = Fight(Side(Host(Copy(6042, 136214)), ucha), Side(Minion(1, 1)), false);
        Assert.Equal([Tokens.MonkeyId, "BG37_330"], result.Ours.Select(m => m.CardId));
        Assert.Equal((44, 44), (result.Ours[0].Attack, result.Ours[0].Health));
    }

    [Fact]
    public void A_golden_chameleon_copies_each_printed_deathrattle_once_and_no_attached_ones()
    {
        var saber = Minion(3, 1, cardId: "BG26_800") with { EntityId = 10493, Enchantments = ["BG37_900e"] };
        var monkey = Minion(4, 4, cardId: "BG37_326") with { EntityId = 2764, ScriptData1 = 2 };
        var host = Host(Copy(10493, 98831), Copy(2764, 136125));

        var result = Fight(Side(host, saber, monkey), Side(Minion(1, 1)), false);
        Assert.Equal(["BG26_800t", "BG26_800t", "BG26_800", "BG37_326"], result.Ours.Select(m => m.CardId));
        Assert.Equal(2, result.Lines("we get BG28_897").Count);
    }

    [Fact]
    public void Neither_an_opposing_source_nor_an_unrelated_creator_can_grant_a_deathrattle()
    {
        var enemy = Minion(1, 1, cardId: "BG37_326") with { EntityId = 12 };
        var saber = Minion(3, 1, cardId: "BG26_800") with { EntityId = 15 };
        var host = Host(Copy(12, 136125), Copy(15, 98831) with { CreatorEntityId = 7 });

        var result = Fight(Side(host, saber), Side(enemy), false);
        Assert.Equal("BG26_800", Assert.Single(result.Ours).CardId);
        Assert.Empty(result.Lines("we get "));
        Assert.Equal(2, result.Lines("they get BG28_897").Count);
    }

    [Theory]
    [InlineData(0, 136214)]
    [InlineData(20, 136214)]
    [InlineData(2, 90425)]
    [InlineData(2, 0)]
    public void A_missing_or_conflicting_visible_source_remains_unresolved(int entity, int dbf)
    {
        var ucha = Minion(6, 6, cardId: "BG37_330") with { EntityId = 2, ScriptData1 = 44, ScriptData2 = 44 };
        var ours = Side(Host(Copy(entity, dbf)), ucha);
        var result = Fight(ours, Side(Minion(1, 1)), false);
        Assert.Empty(result.Lines("summoned"));
        Assert.Equal("missing_input", Assert.Single(CombatSimulator.Explain(ours, false)).Code);
    }
}

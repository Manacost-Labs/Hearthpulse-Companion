using System.Globalization;
using Logix.Power;

namespace Hearthpulse.Core.Replay;

/// <summary>
/// The tavern's prices (<c>docs/match-replay.md</c>, "What the client draws"): the refresh, upgrade and freeze buttons
/// as player values, a tavern spell's and our hero power's as COST on the card.
/// </summary>
public sealed partial class BattlegroundsReplayRecorder
{
    private const string UpgradeCost = "UPGRADE_COST";
    private const string HideCost = "HIDE_COST";
    private const string AlternateCost = "CARD_ALTERNATE_COST";
    private const string CostsHealth = "BACON_COSTS_HEALTH_TO_BUY";

    /// <summary>A price that is not shown: no coin on the card, no upgrade button (the last tavern tier).</summary>
    private const int NoPrice = -1;

    // The button prices last written, and the upgrade button in play.
    private readonly Dictionary<string, int> _buttonPrices = new(StringComparer.Ordinal);
    private int _upgradeButton;

    private void ResetPrices()
    {
        _buttonPrices.Clear();
        _upgradeButton = 0;
    }

    /// <summary>
    /// One of our tavern buttons. The game removes them for each combat (and resets their tags after that) and makes new
    /// ones for the next tavern: only a button in play is read, and one that goes keeps its last price. The freeze
    /// button has no COST tag: it is free.
    /// </summary>
    private void NoteButton(GameState game, Entity entity)
    {
        if (entity.Zone != "PLAY" || entity.Controller != game.LocalPlayerId)
        {
            if (_upgradeButton == entity.Id)
            {
                _upgradeButton = 0;
            }

            return;
        }

        var button = entity.CardId switch
        {
            "TB_BaconShop_8p_Reroll_Button" => "REFRESH_COST",
            "TB_BaconShopLockAll_Button" => "FREEZE_COST",
            var id when id.StartsWith("TB_BaconShopTechUp", StringComparison.Ordinal) => UpgradeCost,
            _ => null,
        };
        if (button == UpgradeCost)
        {
            _upgradeButton = entity.Id;
        }

        if (button is not null)
        {
            WriteButtonPrice(button, Math.Max(0, entity.GetInt(GameTag.Cost)));
        }
    }

    /// <summary>An upgrade that brought no new upgrade button reached the last tier.</summary>
    private void NoteLastTier()
    {
        if (_upgradeButton == 0)
        {
            WriteButtonPrice(UpgradeCost, NoPrice);
        }
    }

    private void WriteButtonPrice(string button, int price)
    {
        if (!_buttonPrices.TryGetValue(button, out var written) || written != price)
        {
            _buttonPrices[button] = price;
            PendingTag(-1, button, string.Create(CultureInfo.InvariantCulture, $"V L {button} {price}"));
        }
    }

    /// <summary>
    /// The number on a card's coin (<c>Actor.ShouldHideCost</c>, <c>m_baconCoinObject</c>): a tavern spell in Bob's offer
    /// and our hero power, unless the game hides it (a passive power) or takes something other than gold.
    /// </summary>
    private static int PriceOf(Entity entity, Shown shown)
    {
        var coin = shown is { Side: 'B', Type: "BATTLEGROUND_SPELL" } or { Side: 'L', Zone: "PLAY", Type: "HERO_POWER" }
                   && entity.GetInt(HideCost) != 1 && entity.GetInt(CostsHealth) != 1 && entity.GetInt(AlternateCost) != 5;
        return coin ? Math.Max(0, entity.GetInt(GameTag.Cost)) : NoPrice;
    }

    /// <summary>A price tag changed on a button or on a card in view.</summary>
    private void NotePrice(GameState game, Entity entity)
    {
        if (entity.CardType == "GAME_MODE_BUTTON")
        {
            NoteButton(game, entity);
        }
        else if (_shown.TryGetValue(entity.Id, out var shown) && PriceOf(entity, shown) is var price && price != shown.Price)
        {
            shown.Price = price;
            PendingTag(shown.Id, GameTag.Cost, string.Create(CultureInfo.InvariantCulture, $"V {shown.Id} {GameTag.Cost} {price}"));
        }
    }
}

using System.Text;
using System.Text.Json.Nodes;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Stats;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Core.Accounts;

/// <summary>
/// The card lists of the events (docs/profile-upload.md): the player's own mulligan, the opponent's deck cards that were
/// played face up, an Arena run's final deck and the Battlegrounds picks the player was offered. Each list is card ids
/// only and is left out whole when the site would refuse any part of it (a list over the site's limit refuses the whole
/// event, HeartPulse <c>trackerIngestion/model.ts</c> <c>listLimits</c>).
/// </summary>
public static partial class ProfileEvents
{
    /// <summary>The site's limit of each mulligan stage (<c>playerMulligan.initial</c> and the rest).</summary>
    public const int MaxMulliganCards = 10;

    /// <summary>The site's limit of <c>opponentDeck.observedCards</c>.</summary>
    public const int MaxObservedCards = 64;

    /// <summary>The site's limit of <c>arena_run.finalDeckCardIds</c>.</summary>
    public const int MaxFinalDeckCards = 40;

    /// <summary>The site's limits of Battlegrounds <c>offers</c>: entries, cards per entry and the turn.</summary>
    public const int MaxOffers = 80;

    public const int MaxOfferedCards = 8;

    public const int MaxOfferTurn = 60;

    /// <summary>A Constructed game's own mulligan and the opponent's deck cards they played face up, when saved.</summary>
    private static void AddCardLists(JsonObject payload, GameRecord game)
    {
        if (PlayerMulligan(game.Mulligan) is { } mulligan)
        {
            payload["playerMulligan"] = mulligan;
        }

        if (OpponentDeck(game.OpponentCards) is { } opponent)
        {
            payload["opponentDeck"] = opponent;
        }
    }

    /// <summary>The run's final deck (<c>finalDeckCardIds</c>) when card data names every card of it.</summary>
    private static void AddFinalDeck(JsonObject payload, ArenaRun run, Func<int, string?>? cardIdOfDbf)
    {
        if (FinalDeck(run, cardIdOfDbf) is { } deck)
        {
            payload["finalDeckCardIds"] = deck;
        }
    }

    /// <summary>
    /// <c>{initial, kept, replaced, after}</c> of the saved mulligan (the offered deck cards, the ones that stayed, the ones
    /// sent back, the hand after it), or null without a seen mulligan or with a card the site would refuse.
    /// </summary>
    private static JsonObject? PlayerMulligan(string? json)
    {
        if (GameCards.Mulligan(json) is not { Offered.Count: > 0 } mulligan)
        {
            return null;
        }

        var kept = mulligan.Kept;
        List<string> after = [.. kept, .. mulligan.Received];
        IReadOnlyList<string>[] stages = [mulligan.Offered, kept, mulligan.Replaced, after];
        if (stages.Any(stage => stage.Count > MaxMulliganCards || stage.Any(id => CardId(id) is null)))
        {
            return null;
        }

        return new JsonObject
        {
            ["initial"] = Strings(mulligan.Offered),
            ["kept"] = Strings(kept),
            ["replaced"] = Strings(mulligan.Replaced),
            ["after"] = Strings(after),
        };
    }

    /// <summary>
    /// <c>{observedCards}</c>: the opponent's starting-deck cards they played face up, in play order with copies, the
    /// first <see cref="MaxObservedCards"/>; null when none. Nothing the opponent did not show is in the column.
    /// </summary>
    private static JsonObject? OpponentDeck(string? json)
    {
        var seen = GameCards.Turns(json).Select(c => CardId(c.CardId)).OfType<string>().Take(MaxObservedCards).ToList();
        return seen.Count == 0 ? null : new JsonObject { ["observedCards"] = Strings(seen) };
    }

    /// <summary>
    /// The card ids of the run's final deck (the deck code of its last game that has one, as Underground Arena changes
    /// the deck during the run), copies repeated; null when no code decodes, a card is unknown or there are too many.
    /// </summary>
    private static JsonArray? FinalDeck(ArenaRun run, Func<int, string?>? cardIdOfDbf)
    {
        if (cardIdOfDbf is null)
        {
            return null;
        }

        var deck = run.Games.Select(g => g.DeckCode)
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => DeckString.TryDecode(code!))
            .LastOrDefault(d => d is { CardCount: > 0 });
        if (deck is null || deck.CardCount > MaxFinalDeckCards)
        {
            return null;
        }

        var ids = new List<string>();
        foreach (var (dbf, count) in deck.Cards.OrderBy(c => c.Key))
        {
            if (CardId(cardIdOfDbf(dbf)) is not { } id)
            {
                return null;
            }

            ids.AddRange(Enumerable.Repeat(id, count));
        }

        return Strings(ids);
    }

    /// <summary>
    /// The Battlegrounds picks the player was offered in a game watched live (<see cref="BgGameDetails.Choices"/>):
    /// <c>[{turn, kind, offered, picked}]</c>. The hero pick is <c>heroOptions</c>. An offer with a card the site would
    /// refuse is left out; <c>picked</c> is null when the game ended before the pick.
    /// </summary>
    private static JsonArray Offers(IReadOnlyList<BgChoice>? choices)
    {
        var offers = new JsonArray();
        foreach (var choice in choices ?? [])
        {
            if (offers.Count >= MaxOffers)
            {
                break;
            }

            var offered = choice.Offered.Select(CardId).ToList();
            if (choice.Turn is < 0 or > MaxOfferTurn || offered.Count is 0 or > MaxOfferedCards || offered.Exists(id => id is null))
            {
                continue;
            }

            offers.Add(new JsonObject
            {
                ["turn"] = choice.Turn,
                ["kind"] = OfferKind(choice.Kind),
                ["offered"] = Strings(offered.OfType<string>()),
                ["picked"] = choice.Picked.Select(CardId).FirstOrDefault(id => id is not null),
            });
        }

        return offers;
    }

    // The site's kinds are hero, discover, trinket, quest, reward, buddy and other; the tracker's "choice" (a pick it
    // could not class) is "other".
    private static string OfferKind(string kind) => kind switch
    {
        "discover" or "trinket" or "quest" or "reward" => kind,
        _ => "other",
    };

    /// <summary>Adds <c>offers</c> when the payload stays within the site's size limit with them.</summary>
    private static void AddOffers(JsonObject payload, IReadOnlyList<BgChoice>? choices)
    {
        var offers = Offers(choices);
        if (offers.Count == 0)
        {
            return;
        }

        payload["offers"] = offers;
        if (Encoding.UTF8.GetByteCount(payload.ToJsonString()) > ProfileEventSchema.MaxPayloadBytes)
        {
            payload.Remove("offers");
        }
    }

    private static JsonArray Strings(IEnumerable<string> values) => new([.. values.Select(v => (JsonNode)JsonValue.Create(v))]);
}

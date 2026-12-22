using System.Globalization;
using System.Text;
using Logix.Power;

namespace Hearthpulse.Core.Replay;

/// <summary>What each side shows: entities in and out of view, their tags, the heroes and the leaderboard.</summary>
public sealed partial class BattlegroundsReplayRecorder
{
    /// <summary>One of our minions moved outside a block (no MOVE_MINION): a move step, one per run of such lines.</summary>
    private void LooseMove(GameState game, Entity entity)
    {
        // A minion entering play gets its slot after its zone: only a minion leaving a slot it had moves.
        if (_combat || _looseMove || !_shown.TryGetValue(entity.Id, out var shown) || shown is not { Side: 'L', Zone: "PLAY", Type: "MINION" }
            || shown.Position == 0 || shown.Position == entity.ZonePosition || entity.Zone != "PLAY")
        {
            return;
        }

        Marker($"M MOVE {shown.Id}");
        _looseMove = true;
    }

    /// <summary>Brings one entity's replay state up to date with the game, under the rule of what the player sees.</summary>
    private void Sync(GameState game, Entity entity, bool received = false)
    {
        if (entity.Id == game.GameEntityId || entity.CardType is "PLAYER" or "GAME" or "ENCHANTMENT")
        {
            return;
        }

        if (entity.CardType == "GAME_MODE_BUTTON")
        {
            NoteButton(game, entity);
            return;
        }

        if (_joinedCombat && entity.Controller == game.OpponentPlayerId && entity.Zone == "PLAY" && entity.GetInt("FROZEN") == 1)
        {
            // Joined during a combat: a frozen card in Bob's play is his offer kept for the next tavern, not the opponent's.
            _offer.Add(entity.Id);
        }

        _shown.TryGetValue(entity.Id, out var shown);
        var waiting = !_combat && game.IsDuos && game.Turn > 0 && game.Turn % 2 == 0 && _lastDuoFight != game.BattlegroundsTurn;
        // The two empty slots can be parked every combat until we select a trinket. They
        // never appear in _shown. Remember only slots observed locally in a tavern.
        if (game.IsDuos && entity.CardType == "BATTLEGROUND_TRINKET")
        {
            if (entity.Controller != game.LocalPlayerId || !TrinketSlots.Contains(entity.CardId))
            {
                _emptyTrinketSlots.Remove(entity.Id);
            }
            else if (!_combat && game.Turn % 2 == 1 && entity.InPlay && !_partnerCards.Contains(entity.Id))
            {
                _emptyTrinketSlots.Add(entity.Id);
            }
        }

        if (game.IsDuos && (_combat || waiting))
        {
            if (waiting && shown is { Side: 'L' }) _ourCards.TryAdd(entity.Id, (shown.Card, shown.Type));
            if (WaitForFighter(game, entity, shown, waiting)) return;
        }

        // The game parks the local panel while our partner fights. Its health and armour can still change.
        // Keep only already visible slots, never an entity from a hidden zone or a card in hand.
        if ((_combat || waiting) && game.IsDuos && entity.Controller == game.LocalPlayerId && entity.Zone == "SETASIDE"
            && shown is { Side: 'L', Zone: "PLAY", Type: "HERO" or "HERO_POWER" or "BATTLEGROUND_TRINKET" or "BATTLEGROUND_QUEST_REWARD" }
            && entity.CardId == shown.Card && entity.CardType == shown.Type)
        {
            _heldPanel.Add(entity.Id);
            return;
        }

        var side = SideOf(game, entity);
        if (side == '\0')
        {
            if (shown is not null)
            {
                Remove(shown, entity.Id, died: shown.Zone == "PLAY" && entity.Zone == "GRAVEYARD" && shown.Type is "MINION" or "HERO");
            }

            return;
        }

        var zone = entity.Zone;
        var position = entity.ZonePosition;
        if (shown is not null && shown.Side == side && shown.Zone == zone && shown.Card == entity.CardId && shown.Type == entity.CardType)
        {
            if (shown.Position != position)
            {
                shown.Position = position;
                PendingTag(shown.Id, "Z", string.Create(CultureInfo.InvariantCulture, $"Z {shown.Id} {position}"));
            }

            return;
        }

        // Every card shown is face up: one moving (bought, played, transformed) keeps its id.
        shown ??= new Shown(++_nextId);
        shown.Side = side;
        shown.Zone = zone;
        shown.Position = position;
        shown.Card = entity.CardId;
        shown.Type = entity.CardType;
        shown.Sigil = IsSigil(entity);
        _shown[entity.Id] = shown;
        _ids[entity.Id] = shown.Id;
        if (side == 'O' && shown.Type == "HERO")
        {
            _opponentHero = entity;
        }

        var line = new StringBuilder(64);
        line.Append(CultureInfo.InvariantCulture, $"E {shown.Id} {side} {zone} {position} {entity.CardId} {Token(entity.CardType)}");
        if (shown.Sigil)
        {
            line.Append(' ').Append(DeitySigil).Append("=1");
        }

        foreach (var tag in shown.Sigil ? SigilTags : CardTagOrder)
        {
            if (entity.GetString(tag) is { Length: > 0 } value && value != "0")
            {
                line.Append(' ').Append(tag).Append('=').Append(Token(value));
            }
        }

        shown.Price = PriceOf(entity, shown);
        if (shown.Price != NoPrice)
        {
            line.Append(CultureInfo.InvariantCulture, $" {GameTag.Cost}={shown.Price}");
        }

        if (received)
        {
            // A second E of the same card may follow. Keep the one that proves the arrival in hand.
            Marker(string.Create(CultureInfo.InvariantCulture, $"M RECEIVE {shown.Id}"), line.ToString());
            return;
        }

        var entry = line.ToString();
        if (_combat && game.IsDuos && side == 'L')
        {
            if (shown is { Zone: "PLAY", Type: "MINION" })
            {
                if (!game.FighterKnown && !_ourCards.ContainsKey(entity.Id) && !FromOurAttack(game))
                {
                    RememberOpeningMinion(entity.Id, shown, entry);
                }
            }
            else
            {
                // A confirmed hand reward can return from SETASIDE before the partner's leg ends.
                _ourCards[entity.Id] = (entity.CardId, entity.CardType);
            }
        }

        PendingCard(shown.Id, entry, full: true);
    }

    private static bool PrivateSlot(Entity entity) => entity.Zone is "HAND" or "SECRET"
        || (entity.InPlay && entity.CardType is not ("MINION" or "HERO"));

    // Remember the first observation, not the visible fighter at the time we flush. Waiting for
    // combat to start can change both controllers. It cannot retroactively identify a hand card.
    private bool WaitForFighter(GameState game, Entity entity, Shown? shown, bool waiting)
    {
        var local = entity.Controller == game.LocalPlayerId;
        if (_ourCards.TryGetValue(entity.Id, out var ours)
            && (!local || ours.Card != entity.CardId || ours.Type != entity.CardType))
        {
            // CHANGE_ENTITY on the table (for instance Tomb Diver) is public and continuous.
            // Never extend that trust to a replacement in hand, a parked card or a new owner.
            if (local && entity.InPlay && entity.IsMinion && shown is { Side: 'L', Zone: "PLAY", Type: "MINION" })
            {
                _ourCards[entity.Id] = (entity.CardId, entity.CardType);
            }
            else
            {
                _ourCards.Remove(entity.Id);
                if (!local || !game.LocalFighterConfirmed) _partnerCards.Add(entity.Id);
            }
        }

        // Changing controller in combat is not a transfer. In particular a hero
        // handoff can move private slots before either the portrait or fighter changes.
        if (!local && entity.Controller > 0 && !_offer.Contains(entity.Id) && shown is not { Side: 'B' }
            && (PrivateSlot(entity) || entity.CardType == "BATTLEGROUND_TRINKET"))
        {
            _partnerCards.Add(entity.Id);
        }

        if (local && !_ourCards.ContainsKey(entity.Id) && PrivateSlot(entity)
            && !game.LocalFighterConfirmed && !_emptyTrinketSlots.Contains(entity.Id))
        {
            if (entity.Zone == "HAND") _unconfirmedHands.Add(entity.Id);
            else _partnerCards.Add(entity.Id);
        }

        if (waiting && shown is null && entity.Zone is "PLAY" or "HAND" or "SECRET")
        {
            _waitingForFighter.Add(entity.Id);
            return true;
        }

        return false;
    }

    private bool WithholdFromLocalSide(GameState game, Entity entity, char seen)
    {
        if (_partnerCards.Contains(entity.Id)) return true;
        if (!_combat || _ourCards.ContainsKey(entity.Id)) return false;
        if (seen == 'P' || game.OtherDuosBoard) return true;
        return PrivateSlot(entity) && !game.LocalFighterConfirmed;
    }

    /// <summary>
    /// Which side shows the entity now: ours (L), Bob's offer (B), the combat opponent's (O), our Duos partner's board in
    /// combat (P), or none. The partner's tavern is never on our screen, so only their table in combat is written.
    /// </summary>
    private char SideOf(GameState game, Entity entity)
    {
        var card = entity.CardId;
        if (card.Length == 0 || card == PlaceholderHero || TrinketSlots.Contains(card))
        {
            return '\0';
        }

        var zone = entity.Zone;
        var type = entity.CardType;
        if (entity.Controller == game.LocalPlayerId)
        {
            // Duos, HDT's model (TagChangeActions.OnHeroEntityChange, BobsBuddyInvoker): while our partner fights for the
            // team, our player's HERO_ENTITY points at the partner's hero and the partner's minions come in under our
            // controller. A minion first shown then is the partner's (P); one of ours already shown stays ours; nothing
            // else of theirs (hero, hero power, trinkets) is written.
            var seen = _shown.TryGetValue(entity.Id, out var shownNow) ? shownNow.Side : '\0';
            // A combat hero can be created on our controller before PLAYER_ID, HERO_ENTITY and the
            // current fighter change. Only the hero confirmed in our tavern can hold our portrait.
            if (game.IsDuos && type == "HERO" && ((_combat && _ownHeroId != 0 && entity.Id != _ownHeroId)
                || (entity.GetInt(GameTag.PlayerId) is > 0 and var owner && owner != game.LocalLobbyId)))
            {
                // Cleanup can clear PLAYER_ID before or after the fight ends, while the copy is still in PLAY.
                _partnerCards.Add(entity.Id);
                return '\0';
            }

            // A summon is public even if its owner is still unknown or its hand was hidden.
            // Only PLAY gets this exception. A partner's hand or panel never follows the minion.
            if (game.IsDuos && _combat && zone == "PLAY" && type == "MINION")
            {
                if (seen is 'P' or 'L') return seen;
                if (_ourCards.ContainsKey(entity.Id)) return 'L';
                if (_partnerCards.Contains(entity.Id) || game.PartnerFighting)
                {
                    _partnerCards.Add(entity.Id);
                    return 'P';
                }

                return 'L';
            }

            if (_unconfirmedHands.Contains(entity.Id) || (zone == "HAND" && !game.VisibleLocalHand(entity))) return '\0';

            if (game.IsDuos && WithholdFromLocalSide(game, entity, seen))
            {
                if (zone is "PLAY" or "HAND" or "SECRET")
                {
                    _partnerCards.Add(entity.Id);
                }

                return '\0';
            }

            return zone switch
            {
                "PLAY" when TableTypes.Contains(type) => 'L',
                "HAND" when CardTypes.Contains(type) => 'L',
                "SECRET" when type == "SPELL" && (entity.Has("QUEST") || IsSigil(entity)) => 'L',
                _ => '\0',
            };
        }

        // A fallback should the partner be a player of their own: only their minions in a fight, never their hero.
        if (_combat && zone == "PLAY" && type == "MINION" && entity.Controller != 0 && entity.Controller == game.PartnerPlayerId)
        {
            return 'P';
        }

        if (entity.Controller != game.OpponentPlayerId)
        {
            return '\0';
        }

        if (zone == "SECRET")
        {
            // The combat opponent's Deity sigil, revealed for the fight; never a secret of theirs.
            return _combat && IsSigil(entity) ? 'O' : '\0';
        }

        if (zone != "PLAY")
        {
            return '\0';
        }

        // The innkeeper's slot holds Bob's offer in the tavern and the combat opponent in combat; a hero there is the
        // opponent's only with a leaderboard slot (Bob has none).
        return _combat
            ? TableTypes.Contains(type) && (type != "HERO" || entity.GetInt(GameTag.PlayerId) > 0) && !_offer.Contains(entity.Id) ? 'O' : '\0'
            : CardTypes.Contains(type) ? 'B' : '\0';
    }

    /// <summary>True for our team, false for the opponent, null when the attack gives no team result.</summary>
    private bool? TeamAttacker(GameState game, Entity hero)
    {
        if (!game.PartnerFighting && _shown.TryGetValue(hero.Id, out var shown))
        {
            return shown.Side == 'L';
        }

        // Incoming damage while our partner fights is measured once on our own hero in EndCombat.
        return game.IsDuos && _opponentHero is { Zone: "PLAY" } enemy && _shown.ContainsKey(enemy.Id) && game.IsTeamAttacker(hero)
            ? true : null;
    }

    /// <summary>
    /// Our own hero: the one noted outside combat (<see cref="NoteOwnHero"/>), so a partner's fight, where our player's
    /// hero entity is theirs, never makes their hero ours; before any note, the player's hero.
    /// </summary>
    private Entity? OwnHero(GameState game) =>
        _ownHeroId != 0 && game.Entities.GetValueOrDefault(_ownHeroId) is { } own ? own : game.LocalLobbyHero;

    /// <summary>Outside combat only: our player's hero now (the tavern is always ours).</summary>
    private void NoteOwnHero(GameState game)
    {
        // Only a hero of our own controller: our player's hero entity may still point at the partner's at the tavern's start.
        if (_combat || game.LocalLobbyHero is not { } hero || hero.Controller != game.LocalPlayerId || _partnerCards.Contains(hero.Id)
            || (game.IsDuos && hero.GetInt(GameTag.PlayerId) is > 0 and var player && player != game.LocalLobbyId))
        {
            return;
        }

        _ownHeroId = hero.Id;
    }

    private void Remove(Shown shown, int entityId, bool died)
    {
        _shown.Remove(entityId);
        _died |= died;
        PendingCard(shown.Id, string.Create(CultureInfo.InvariantCulture, $"{(died ? 'Y' : 'X')} {shown.Id}"), full: false);
    }

    private void NoteHero(Entity entity)
    {
        if (entity.CardType == "HERO" && entity.GetInt(GameTag.PlayerId) > 0)
        {
            _heroes.Add(entity.Id);
            _leadersDirty = true;
        }
    }

    /// <summary>
    /// The leaderboard rows that changed: per player slot, the hero the leaderboard shows (the oldest hero entity of the
    /// slot set aside, or our hero; combat copies are newer), its place, health, armor and tavern tier.
    /// </summary>
    private void WriteLeaders(GameState game)
    {
        if (!_leadersDirty)
        {
            return;
        }

        _leadersDirty = false;
        foreach (var (slot, line) in LeaderLines(game))
        {
            _leaders[slot] = line;
            PendingTag(-100 - slot, "L", line);
        }
    }

    /// <summary>
    /// Writes the leaderboard as it is now ahead of a step line that takes the table at once (<c>f</c>, <c>R</c>): a
    /// pending row of the same slot is older and is dropped.
    /// </summary>
    private void WriteLeadersNow(GameState game)
    {
        _leadersDirty = false;
        foreach (var (slot, line) in LeaderLines(game))
        {
            if (_tagLines.Remove((-100 - slot, "L"), out var index))
            {
                _pending[index] = null;
            }

            _leaders[slot] = line;
            Write(line);
        }
    }

    /// <summary>The rows that differ from the ones written.</summary>
    private List<(int Slot, string Line)> LeaderLines(GameState game)
    {
        var local = OwnHero(game);
        var rows = new SortedDictionary<int, Entity>();
        foreach (var id in _heroes)
        {
            if (game.Entities.GetValueOrDefault(id) is not { } hero || hero.CardId.Length == 0 || hero.CardId == PlaceholderHero
                || hero.GetInt(GameTag.PlayerLeaderboardPlace) <= 0 || (hero.Zone != "SETASIDE" && hero != local))
            {
                continue;
            }

            var slot = game.LobbySlot(hero);
            if (!rows.TryGetValue(slot, out var other) || hero.Id < other.Id)
            {
                rows[slot] = hero;
            }
        }

        var lines = new List<(int Slot, string Line)>();
        foreach (var (slot, hero) in rows)
        {
            var mine = hero == local;
            var tier = hero.GetInt(GameTag.PlayerTechLevel) is > 0 and var t ? t : mine ? game.LocalPlayerEntity?.GetInt(GameTag.PlayerTechLevel) ?? 0 : 0;
            var line = string.Create(CultureInfo.InvariantCulture,
                $"L {slot} {(mine ? 'L' : '-')} {hero.CardId} {hero.GetInt(GameTag.PlayerLeaderboardPlace)} {Math.Max(0, hero.Health)} {hero.GetInt(GameTag.Armor)} {tier}");
            if (_leaders.GetValueOrDefault(slot) != line)
            {
                lines.Add((slot, line));
            }
        }

        return lines;
    }

    /// <summary>
    /// Duos: the hero of our partner's leaderboard row (the lobby slot in our BACON_DUO_TEAMMATE_PLAYER_ID), which the
    /// game shows beside ours; null in other games or before that row is written.
    /// </summary>
    internal string? PartnerHero(GameState game) =>
        game.IsDuos && game.LocalPlayerEntity?.GetInt(GameTag.BaconDuoTeammatePlayerId) is > 0 and var slot
        && _leaders.GetValueOrDefault(slot) is { } row ? row.Split(' ')[3] : null;

    private string IdOf(int entityId) =>
        entityId > 0 && _ids.TryGetValue(entityId, out var id) ? id.ToString(CultureInfo.InvariantCulture) : "-";

    private List<string> Ours(params string[] zoneAndTypes)
    {
        var zone = zoneAndTypes[0];
        return _shown.Values
            .Where(s => s.Side == 'L' && !s.Sigil && s.Zone == zone && (zoneAndTypes.Length == 1 || zoneAndTypes.Skip(1).Contains(s.Type)))
            .OrderBy(s => s.Position).ThenBy(s => s.Id)
            .Select(s => s.Card)
            .ToList();
    }

    private static int Seconds(GameState game) => Math.Max(0, (int)(game.LastActivity - game.StartedAt).TotalSeconds);
}

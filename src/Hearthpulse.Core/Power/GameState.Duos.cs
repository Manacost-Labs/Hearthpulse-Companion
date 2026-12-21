namespace Hearthpulse.Core.Power;

public sealed partial class GameState
{
    // In Duos the same controller can represent both boards. Keep the actual tavern entity so that
    // history follows our updated armour and place while HERO_ENTITY points to a temporary portrait.
    private Entity? _tavernHero;
    private int _tavernPlayerId;
    private int _tavernAt = -1;
    private int _fighter;
    private int _announcedFighter;

    internal Entity? LocalLobbyHero
    {
        get
        {
            var hero = LocalHero;
            if (!IsDuos) return hero;
            if (hero == _tavernHero || hero is null || hero.Controller != LocalPlayerId) return _tavernHero;
            var id = hero.GetInt(GameTag.PlayerId);
            if (id > 0 && id == TeammateId) return _tavernHero;
            if (_tavernHero is null) return hero;
            // A real hero replacement in the tavern keeps our lobby slot.
            return Turn % 2 == 1 && hero.InPlay && id > 0 && id == _tavernPlayerId ? hero : _tavernHero;
        }
    }

    private int TeammateId => LocalPlayerEntity?.GetInt(GameTag.BaconDuoTeammatePlayerId) ?? 0;

    // PLAYER_ID is a lobby slot, which can differ from CONTROLLER. Only fall back to the latter for
    // recordings without an explicit slot.
    internal int LocalLobbyId => _tavernPlayerId > 0 ? _tavernPlayerId :
        LocalLobbyHero?.GetInt(GameTag.PlayerId) is > 0 and var id ? id : LocalPlayerId;

    // When the game clears PLAYER_ID during cleanup the leaderboard still has the same owner.
    internal int LobbySlot(Entity hero) => hero == _tavernHero && _tavernPlayerId > 0
        ? _tavernPlayerId : hero.GetInt(GameTag.PlayerId);

    private void RememberTavernHero()
    {
        if (_tavernAt == BattlegroundsTurn || LocalHero is not { InPlay: true, IsHero: true } hero || hero.Controller != LocalPlayerId
            || hero.CardId is "" or "TB_BaconShop_HERO_PH")
        {
            return;
        }

        var id = hero.GetInt(GameTag.PlayerId);
        if ((id > 0 && id == TeammateId) || (_tavernPlayerId > 0 && id != _tavernPlayerId)) return;
        _tavernHero = hero;
        _tavernPlayerId = id;
        _tavernAt = BattlegroundsTurn;
    }

    internal int LocalFighterId
    {
        get
        {
            if (_fighter != 0) return _fighter;
            // Joining a combat in progress: a copy may be shown before it has a team tag.
            if (TeammateId > 0 && LocalPlayerEntity?.GetInt(GameTag.CurrentCombatPlayerId) is > 0 and var current
                && (current == TeammateId || current == LocalLobbyId))
            {
                return current;
            }

            return LocalHero?.GetInt(GameTag.PlayerId) ?? 0;
        }
    }

    internal bool PartnerFighting
    {
        get
        {
            if (!IsDuos) return false;
            var id = LocalFighterId;
            if (id > 0 && id == LocalLobbyId) return false;
            if (id > 0 && id == TeammateId) return true;
            return _tavernHero is not null && LocalHero is { } hero && hero != _tavernHero && OnOurTeam(hero);
        }
    }

    // Unknown or contradictory team data is not enough to show a partner's table. It still
    // rules out using that table as our own or revealing a new card in the shared controller's hand.
    internal bool OtherDuosBoard => IsDuos && (PartnerFighting ||
        (_tavernPlayerId > 0 && LocalFighterId is > 0 and var id && id != _tavernPlayerId));

    // Both signals must agree before a new card in the shared controller's hand can be ours.
    // LocalFighterId alone may just be the portrait left over from the tavern.
    internal bool LocalFighterConfirmed => _fighter > 0 && _fighter == _tavernPlayerId && _announcedFighter == _fighter
        && LocalPlayerEntity?.GetInt(GameTag.CurrentCombatPlayerId) == _fighter
        && LocalHero is { InPlay: true } hero && hero == _tavernHero && hero.GetInt(GameTag.PlayerId) == _fighter;

    internal bool FighterKnown => _fighter > 0 || PartnerFighting;

    // A combat portrait can change while the proposed target still belongs to the previous fighter.
    // The target tag inside this attack is evidence. A tag left on the game from an older attack is not.
    internal bool TargetsAnotherHero(Entity entity, string tag, Entity? defender)
    {
        if (!IsDuos || defender is null) return false;
        if (tag == "PROPOSED_DEFENDER" && entity.Id == GameEntityId)
        {
            return entity.GetInt(tag) is > 0 and var target && target != defender.Id
                && !LocalCombatCopy(Entities.GetValueOrDefault(target));
        }

        return tag == GameTag.Defending && entity.IsHero && entity.GetInt(tag) == 1 && entity != defender
            && !LocalCombatCopy(entity);
    }

    private bool LocalCombatCopy(Entity? target) =>
        target is { IsHero: true, InPlay: true } && target == LocalHero && target.Controller == LocalPlayerId
        && target.GetInt(GameTag.PlayerId) == LocalLobbyId && LocalLobbyId > 0 && !PartnerFighting;

    private bool OnOurTeam(Entity hero)
    {
        var team = LocalPlayerEntity?.GetInt(GameTag.BaconDuoTeamId) ?? 0;
        if (team == 0) team = _tavernHero?.GetInt(GameTag.BaconDuoTeamId) ?? 0;
        return team > 0 && hero.GetInt(GameTag.BaconDuoTeamId) == team;
    }

    // With no phase marker the partner's portrait can identify the first fighter earlier than the
    // fighter tag. Begin before their minions appear under our controller. A slot alone is not proof.
    internal bool DuosCombatSignal(Entity entity, string tag)
    {
        if (!IsDuos || Turn <= 0 || Turn % 2 != 0) return false;
        if (tag == GameTag.CurrentCombatPlayerId) return entity == LocalPlayerEntity && entity.GetInt(tag) > 0;
        if (!IsPortraitSignal(entity, tag) || LocalHero is not { IsHero: true, InPlay: true } hero) return false;
        return PartnerFighting && hero.Controller == LocalPlayerId
            && hero.GetInt(GameTag.PlayerId) is > 0 and var owner && IsPartner(hero, owner);
    }

    private bool IsPortraitSignal(Entity entity, string tag) => tag switch
    {
        GameTag.HeroEntity or GameTag.BaconDuoTeammatePlayerId => entity == LocalPlayerEntity,
        GameTag.BaconDuoTeamId => entity == LocalHero || entity == LocalPlayerEntity || entity == _tavernHero,
        GameTag.PlayerId => entity == LocalHero,
        _ => false,
    };

    private bool IsPartner(Entity hero, int owner) => TeammateId > 0 ? owner == TeammateId : OnOurTeam(hero);

    // A combat copy can land the final hit before the portrait changes. Require confirmation
    // of both the owner and the active fighter, since the controller alone can represent either.
    internal bool IsTeamAttacker(Entity hero)
    {
        if (hero.Controller != LocalPlayerId) return false;
        if (!PartnerFighting && hero == LocalLobbyHero) return true;
        var owner = hero.GetInt(GameTag.PlayerId);
        return owner > 0 && (PartnerFighting ? IsPartner(hero, owner) : owner == LocalLobbyId)
            && (hero == LocalHero || LocalPlayerEntity?.GetInt(GameTag.CurrentCombatPlayerId) == owner);
    }

    // The portrait and current fighter can arrive in either order. The latest positive, confirmed
    // member wins. A zero during cleanup or a change to an unrelated hero cannot identify the next leg.
    internal void NoteDuosTag(Entity entity, string tag)
    {
        if (!IsDuos) return;
        if (entity.Id == GameEntityId)
        {
            if (tag == GameTag.Turn)
            {
                _announcedFighter = _fighter = 0;
                if (Turn > 0 && Turn % 2 == 0) RememberTavernHero();
            }
            else if ((tag == GameTag.BoardVisualState && entity.GetInt(tag) == 2)
                || (tag == GameTag.BaconInCombatPhase && entity.GetInt(tag) == 1))
            {
                RememberTavernHero();
            }

            return;
        }

        if (Turn <= 0 || Turn % 2 != 0 || LocalPlayerEntity is not { } local) return;
        if (tag == GameTag.PlayerId && entity == _tavernHero && _tavernPlayerId == 0
            && entity.GetInt(tag) is > 0 and var restored && restored != TeammateId)
        {
            _tavernPlayerId = restored;
        }

        int id;
        if (tag == GameTag.CurrentCombatPlayerId && entity == local)
        {
            _announcedFighter = id = local.GetInt(tag);
            if (id > 0 && TeammateId <= 0 && id != LocalLobbyId) _fighter = 0;
        }
        else if (IsPortraitSignal(entity, tag) && LocalHero is { } hero)
        {
            // Restoring our lobby slot or team is not a switch to our board. The tavern
            // portrait can stay active until well after the partner's minions arrive.
            if (hero == _tavernHero && tag != GameTag.HeroEntity) return;
            id = hero == _tavernHero ? LocalLobbyId : hero.GetInt(GameTag.PlayerId);
        }
        else
        {
            return;
        }

        if (id <= 0) return;
        if (id == TeammateId || id == LocalLobbyId || (TeammateId <= 0 && LocalHero is { } current
            && current != _tavernHero && current.GetInt(GameTag.PlayerId) == id && OnOurTeam(current)))
        {
            _fighter = id;
        }
    }
}

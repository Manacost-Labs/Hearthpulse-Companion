namespace Hearthpulse.Core.Power;

public sealed partial class GameState
{
    // In Duos the same controller can represent both boards. Keep the actual tavern entity so that
    // history follows our updated armour and place while HERO_ENTITY points to a temporary portrait.
    private Entity? _tavernHero;
    private int _tavernPlayerId;
    private int _fighter;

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

    private void RememberTavernHero()
    {
        if (LocalHero is not { InPlay: true, IsHero: true } hero || hero.Controller != LocalPlayerId
            || hero.CardId is "" or "TB_BaconShop_HERO_PH")
        {
            return;
        }

        var id = hero.GetInt(GameTag.PlayerId);
        if ((id > 0 && id == TeammateId) || (_tavernPlayerId > 0 && id != _tavernPlayerId)) return;
        _tavernHero = hero;
        _tavernPlayerId = id;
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
            return _tavernHero is not null && LocalHero is { } hero && hero != _tavernHero
                && hero.GetInt(GameTag.BaconDuoTeamId) is > 0 and var team && team == TeamOf(LocalPlayerId);
        }
    }

    // A combat copy can land the final hit before the portrait changes. Require confirmation
    // of both the owner and the active fighter, since the controller alone can represent either.
    internal bool IsTeamAttacker(Entity hero)
    {
        if (hero.Controller != LocalPlayerId) return false;
        if (!PartnerFighting && hero == LocalLobbyHero) return true;
        var owner = hero.GetInt(GameTag.PlayerId);
        var expected = PartnerFighting ? TeammateId : LocalLobbyId;
        return owner > 0 && owner == expected
            && (hero == LocalHero || LocalPlayerEntity?.GetInt(GameTag.CurrentCombatPlayerId) == owner);
    }

    // The portrait and current fighter can arrive in either order. The latest positive, confirmed
    // member wins. A zero during cleanup or a change to an unrelated hero cannot identify the next leg.
    internal void NoteDuosTag(Entity entity, string tag)
    {
        if (tag == GameTag.Turn && entity.Id == GameEntityId)
        {
            _fighter = 0;
            if (Turn > 0 && Turn % 2 == 0) RememberTavernHero();
            return;
        }

        if (Turn <= 0 || Turn % 2 != 0 || LocalPlayerEntity is not { } local || TeammateId <= 0) return;
        int id;
        if (tag == GameTag.CurrentCombatPlayerId && entity == local)
        {
            id = local.GetInt(tag);
        }
        else if (((tag == GameTag.HeroEntity && entity == local) || (tag == GameTag.PlayerId && entity == LocalHero))
                 && LocalHero is { } hero)
        {
            id = tag == GameTag.HeroEntity && hero == _tavernHero ? LocalLobbyId : hero.GetInt(GameTag.PlayerId);
        }
        else
        {
            return;
        }

        if (id > 0 && (id == TeammateId || id == LocalLobbyId)) _fighter = id;
    }
}

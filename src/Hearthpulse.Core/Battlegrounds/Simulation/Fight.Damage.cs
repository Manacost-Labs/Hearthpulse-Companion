using Hearthpulse.Core.Battlegrounds.Effects;

namespace Hearthpulse.Core.Battlegrounds;

/// <summary>Damage and its batches: shields, poison and venom, kills, and the damage events effects react to.</summary>
public sealed partial class Fight
{
    /// <summary>
    /// Deals effect damage (Divine Shield, Poisonous and Venomous of the source apply) and fires damage hooks.
    /// The target dies at the next death phase.
    /// </summary>
    /// <returns>Damage dealt (0 when Divine Shield absorbed it or the target is not on the board).</returns>
    public int DealDamage(Unit? source, Unit target, int amount) => DamageCore(source, target, amount);

    /// <summary>Destroys a minion; it dies at the next death phase.</summary>
    public void Destroy(Unit target, Unit? source = null)
    {
        if (!target.IsOnBoard || target.IsDying)
        {
            return;
        }

        target.MarkedForDeath = true;
        target.Killer ??= source;
        if (Tracing) Trace($"{Name(target)} is destroyed");
        if (source is not null)
        {
            Fire(new DamageEvent(source, target, 0, Killed: true));
        }
    }

    private int DamageCore(Unit? source, Unit target, int amount)
    {
        if (amount <= 0 || !target.IsOnBoard)
        {
            return 0;
        }

        if (target.AttackDepth > 0 && (target.ImmuneWhileAttacking || target.ImmuneAttackDepth > 0))
        {
            // Immune: no damage, so Divine Shield stays and Poisonous/Venomous do not apply.
            if (Tracing) Trace($"{Name(target)} is immune");
            return 0;
        }

        if (target.DivineShield)
        {
            // Power.log 15.12 12:24: DIVINE_SHIELD_DAMAGE advances to 1, 2 and 3. Only hit 3 clears DIVINE_SHIELD.
            // Spend the hit now so another hit in this damage batch sees the remaining shield.
            var remaining = --target.ShieldHits;
            if (Tracing) Trace(remaining == 0 ? $"{Name(target)} loses Divine Shield" : $"{target} (Divine Shield holds, {remaining} left)");
            // Power.log 20.12 L414610–414671. The Mecherel's new shield absorbs the very next hit of
            // this cleave. Damage and shield-loss observers still see the complete exchange afterwards.
            if (remaining == 0) Raise(target.Side, Hook.ShieldRecovery, target);
            Emit(new DamageEvent(source, target, amount, Killed: false, RemainingShieldHits: remaining));
            return 0;
        }

        var wasAlive = !target.IsDying;
        target.Health = (int)Math.Clamp((long)target.Health - amount, -1_000_000_000, int.MaxValue);
        var venomLost = false;
        if (source is not null && (source.Poisonous || source.Venomous))
        {
            target.Health = Math.Min(target.Health, 0);
            venomLost = source.Venomous;
            source.Venomous = false;
        }

        var killed = wasAlive && target.IsDying;
        if (killed && source is not null)
        {
            target.Killer = source;
        }

        if (Tracing) Trace($"{Name(target)} takes {amount}{(source is null ? string.Empty : " from " + Name(source))}");
        Emit(new DamageEvent(source, target, amount, killed, venomLost));
        return amount;
    }

    private void BeginDamageBatch() => _batchDepth++;

    private void EndDamageBatch()
    {
        if (--_batchDepth > 0 || _batch is not { Count: > 0 } events)
        {
            return;
        }

        // Hooks may start a nested attack with its own batch: it gets a fresh list.
        _batch = null;
        foreach (var e in events)
        {
            Fire(e);
        }

        events.Clear();
        _batch ??= events;
    }

    private void QueueDamageEvent(DamageEvent e) => (_batch ??= new List<DamageEvent>()).Add(e);

    private void Emit(DamageEvent e)
    {
        if (((Ours.Hooks | Theirs.Hooks) & DamageHooks) == 0)
        {
            return;
        }

        if (_batchDepth > 0)
        {
            QueueDamageEvent(e);
        }
        else
        {
            Fire(e);
        }
    }

    private void Fire(DamageEvent e)
    {
        if (e.ShieldGained)
        {
            Raise(e.Target.Side, Hook.FriendlyGainedBonusKeyword, e.Target, amount: (int)Keyword.DivineShield);
            return;
        }

        if (e.RemainingShieldHits is { } remaining)
        {
            if (remaining == 0) Raise(e.Target.Side, Hook.ShieldLost, e.Target);
            Raise(e.Target.Side, Hook.FriendlyShieldPrevented, e.Target, e.Source, e.Amount);
            return;
        }

        if (e.Amount > 0 && (e.Target.Hooks & Hook.Damaged) != 0)
        {
            foreach (var effect in e.Target.Effects)
            {
                if ((effect.Hooks & Hook.Damaged) != 0)
                {
                    effect.OnDamaged(this, e.Target, e.Source, e.Amount);
                }
            }
        }

        if (e.Amount > 0)
        {
            Raise(e.Target.Side, Hook.FriendlyDamaged, e.Target, e.Source, e.Amount);
        }

        if (e.Source is not { } source)
        {
            return;
        }

        if (e.VenomLost)
        {
            Raise(source.Side, Hook.VenomLost, source);
        }

        if (e.Amount > 0)
        {
            Raise(source.Side, Hook.FriendlyDealtDamage, source, e.Target, e.Amount);
        }

        if (e.Killed && (source.Hooks & Hook.Kill) != 0)
        {
            foreach (var effect in source.Effects)
            {
                if ((effect.Hooks & Hook.Kill) != 0)
                {
                    effect.AfterKill(this, source, e.Target);
                }
            }
        }
    }

    // ShieldGained records a gain even if the next hit breaks it. For hits, RemainingShieldHits is null for
    // actual damage, zero for a broken shield, positive for a shield that held.
    internal readonly record struct DamageEvent(Unit? Source, Unit Target, int Amount, bool Killed, bool VenomLost = false,
                                                 int? RemainingShieldHits = null, bool ShieldGained = false);
}

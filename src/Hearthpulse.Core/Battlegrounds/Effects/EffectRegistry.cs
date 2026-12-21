using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Hearthpulse.Core.Battlegrounds.Effects;

/// <summary>
/// Card id → <see cref="CombatEffect"/>, found once by reflection from <see cref="CardEffectAttribute"/>s, so adding an
/// effect means adding a class file and nothing else. Immutable and thread-safe after construction.
/// </summary>
public sealed class EffectRegistry
{
    private static readonly Lazy<EffectRegistry> DefaultRegistry = new(() => FromAssembly(typeof(CombatEffect).Assembly));
    private static readonly CombatEffect[] NoEffects = [];

    // Key: normal card id. Golden-specific registrations win over "both" ones for golden minions, and vice versa.
    private readonly Dictionary<string, CombatEffect[]> _normal = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CombatEffect[]> _golden = new(StringComparer.Ordinal);
    private readonly List<string> _problems = new();
    private readonly bool _creationBattlecries;

    [UnconditionalSuppressMessage("Trimming", "IL2072", Justification = "Effect classes are created by reflection; a trimmed or Native AOT host keeps every type of this assembly (BGSim.Server: TrimmerRootAssembly).")]
    private EffectRegistry(IEnumerable<Type> types)
    {
        var normalExplicit = new HashSet<string>(StringComparer.Ordinal);
        var goldenExplicit = new HashSet<string>(StringComparer.Ordinal);
        // Sorted so that the outcome (including which duplicate wins) does not depend on reflection order.
        foreach (var type in types.Distinct().OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            if (type == typeof(Deaths.CreationBattlecry))
            {
                // A Creation keeps the first part's card id. The second part is keyed by dbf id.
                _creationBattlecries = true;
                continue;
            }

            var attributes = type.GetCustomAttributes<CardEffectAttribute>(inherit: false).ToList();
            if (attributes.Count == 0)
            {
                continue;
            }

            if (!typeof(CombatEffect).IsAssignableFrom(type) || type.IsAbstract)
            {
                _problems.Add($"{type.FullName}: [CardEffect] on a type that is not a concrete CombatEffect");
                continue;
            }

            CombatEffect effect;
            try
            {
                effect = (CombatEffect)Activator.CreateInstance(type, nonPublic: true)!;
            }
            catch (Exception ex) when (ex is MissingMethodException or TargetInvocationException or MemberAccessException)
            {
                _problems.Add($"{type.FullName}: cannot create ({ex.GetBaseException().Message})");
                continue;
            }

            foreach (var attribute in attributes)
            {
                var (cardId, goldenId) = CombatRelevance.Normalize(attribute.CardId);
                var filter = goldenId ? GoldenFilter.GoldenOnly : attribute.Golden;
                var isExplicit = filter != GoldenFilter.Both;
                if (filter != GoldenFilter.GoldenOnly)
                {
                    Register(_normal, normalExplicit, cardId, effect, type, "normal", isExplicit);
                }

                if (filter != GoldenFilter.NormalOnly)
                {
                    Register(_golden, goldenExplicit, cardId, effect, type, "golden", isExplicit);
                }
            }
        }
    }

    /// <summary>Every effect class in Hearthpulse.Core.</summary>
    public static EffectRegistry Default => DefaultRegistry.Value;

    public static EffectRegistry Empty { get; } = new(Array.Empty<Type>());

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "Effect classes are found by reflection over the assembly; a trimmed or Native AOT host keeps every type of it (BGSim.Server: TrimmerRootAssembly).")]
    public static EffectRegistry FromAssembly(Assembly assembly)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            types = ex.Types.Where(t => t is not null).ToArray()!;
        }

        return new EffectRegistry(types);
    }

    /// <summary>A registry of just these effect classes (tests).</summary>
    public static EffectRegistry FromTypes(params Type[] types) => new(types);

    /// <summary>Registration problems: duplicate card ids, attributes on non-effect types, classes that cannot be created.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>Normal card ids with an effect for the normal version.</summary>
    public IReadOnlyCollection<string> NormalCardIds => _normal.Keys;

    /// <summary>The effect for a card (normal or golden id), or null when none is registered.</summary>
    public CombatEffect? Get(string cardId, bool golden)
    {
        var effects = Lookup(cardId, golden);
        return effects.Length > 0 ? effects[0] : null;
    }

    /// <summary>
    /// True when the card's effect is simulated for this side. Effects that need a hand are not simulated for the
    /// opponent, whose hand is hidden.
    /// </summary>
    public bool Implements(string cardId, bool golden, bool isOpponent = false) =>
        Get(cardId, golden) is { } effect && !(isOpponent && effect.NeedsHand);

    internal bool MissingCreationBattlecry(SimSide side, SimMinion m) =>
        m.CreationPart > 0 && (m.Mechanics & CardMechanic.Battlecry) != 0
        && (!_creationBattlecries || Deaths.CreationBattlecry.For(m.CreationPart) is null)
        && (SimInputs.CombatMinions(side).Any(unit => unit.CardId is "BG37_Giant_300" or "BG34_Giant_041")
            || side.Extras.Contains("BG32_MagicItem_415"));

    /// <summary>The card's effects, including an Undead Creation's second part, followed by its enchantments.</summary>
    internal CombatEffect[] EffectsFor(SimMinion minion)
    {
        var card = minion.CardId.Length > 0 && !minion.IsUncrewedShip ? Lookup(minion.CardId, minion.Golden) : NoEffects;
        if (_creationBattlecries && minion.CreationPart > 0 && Deaths.CreationBattlecry.For(minion.CreationPart) is { } battlecry)
        {
            card = [.. card, battlecry];
        }

        if (minion.Enchantments.Count == 0)
        {
            return card;
        }

        List<CombatEffect>? all = null;
        foreach (var enchantment in minion.Enchantments)
        {
            var effects = Lookup(enchantment, golden: false);
            if (effects.Length > 0)
            {
                (all ??= new List<CombatEffect>(card)).Add(effects[0]);
            }
        }

        if (minion.CardId == "BG37_321" && minion.Enchantments.Contains(Deaths.CunningChameleon.Enchantment))
        {
            (all ??= new List<CombatEffect>(card)).Add(Deaths.CunningChameleon.Instance);
        }

        if (minion.EstimatedDeathrattle is { } id && Get(id, golden: false) is { } estimated
            && (all ?? card.AsEnumerable()).All(effect => (effect.Hooks & Hook.Deathrattle) == 0))
        {
            (all ??= new List<CombatEffect>(card)).Add(estimated);
        }

        return all?.ToArray() ?? card;
    }

    private CombatEffect[] Lookup(string cardId, bool golden)
    {
        if (cardId.Length == 0)
        {
            return NoEffects;
        }

        if (_normal.Count == 0 && _golden.Count == 0)
        {
            return NoEffects;
        }

        if ((golden ? _golden : _normal).TryGetValue(cardId, out var direct))
        {
            return direct;
        }

        // A golden card id passed directly.
        var (normalId, isGoldenId) = CombatRelevance.Normalize(cardId);
        return isGoldenId && _golden.TryGetValue(normalId, out var byGoldenId) ? byGoldenId : NoEffects;
    }

    /// <summary>
    /// A NormalOnly/GoldenOnly registration overrides a "both" one for that version; two registrations of the same
    /// kind for one card are a mistake (reported in <see cref="Problems"/>; the first by type name is kept).
    /// </summary>
    private void Register(Dictionary<string, CombatEffect[]> map, HashSet<string> explicitIds, string cardId, CombatEffect effect,
                          Type type, string version, bool isExplicit)
    {
        if (map.TryGetValue(cardId, out var existing))
        {
            var existingExplicit = explicitIds.Contains(cardId);
            if (existingExplicit == isExplicit)
            {
                _problems.Add($"{cardId} ({version}): registered by both {existing[0].GetType().FullName} and {type.FullName}");
                return;
            }

            if (existingExplicit)
            {
                return;
            }
        }

        map[cardId] = [effect];
        if (isExplicit)
        {
            explicitIds.Add(cardId);
        }
    }
}

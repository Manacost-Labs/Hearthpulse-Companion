namespace Hearthpulse.Core.Battlegrounds;

public sealed partial class BattlegroundsMeta
{
    // The two HTTP reads may finish before the direct API. Keep the original /stats answer for that
    // case: the fallback's brackets, date and source must not influence the direct API's merge.
    internal bool IsHeroFallback { get; init; }
    internal BattlegroundsMeta? SharedWithoutFallback { get; init; }
}

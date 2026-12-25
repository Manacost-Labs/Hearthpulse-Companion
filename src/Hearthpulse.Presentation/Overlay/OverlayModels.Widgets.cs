using Hearthpulse.Core;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>An alternative archetype of the opponent; <see cref="Fraction"/> is its chance for the bar.</summary>
/// <param name="Tier">Its meta tier as on the site (<see cref="OverlayTiers.Meta"/>), or empty.</param>
public sealed record ArchetypeRow(string Name, string Chance, double Fraction, string Tier = "") : IImmutableView;

/// <summary>A card the opponent's archetype usually runs and it has not shown yet.</summary>
public sealed record LikelyTile(string CardId, string Name, int Cost, string Chance) : IImmutableView;

/// <summary>
/// One player's turn timer: while its turn runs, the time spent and the limit (or the time left once the rope burns);
/// otherwise its last turn. <see cref="Average"/> is its average turn this game.
/// </summary>
/// <param name="Left">The time left on the rope ("0:12"), or empty while it does not burn.</param>
public sealed record TurnTimerSide(string Label, bool Active, bool Rope, string Time, string Detail, string Average, string Left = "") : IImmutableView
{
    /// <summary>The one number on the board: the time left on the rope, else the time spent (the last turn's between turns).</summary>
    public string Number => Left.Length > 0 ? Left : Time;

    /// <summary>There is a turn to speak of; before the player's first one the timer does not show.</summary>
    public bool Known => Active || Time != "—";

    public static TurnTimerSide Idle { get; } = new(string.Empty, false, false, "—", string.Empty, string.Empty);
}

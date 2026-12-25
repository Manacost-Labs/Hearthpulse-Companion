using Hearthpulse.Core.Replay;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>The ribbon of turns under the table (<see cref="MatchPage.Ribbon"/>).</summary>
public sealed partial class MatchViewModel
{
    private IReadOnlyList<MatchRibbonItem> _ribbon = [];

    public IReadOnlyList<MatchRibbonItem> Ribbon { get => _ribbon; private set => Set(ref _ribbon, value); }

    private void MoveRibbon(int frame)
    {
        foreach (var turn in _ribbon)
        {
            turn.Move(frame);
        }
    }
}

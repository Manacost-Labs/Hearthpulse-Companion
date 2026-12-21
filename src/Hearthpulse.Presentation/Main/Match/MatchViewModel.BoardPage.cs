using System.ComponentModel;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Replay3D;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>
/// What the board's page in the Replay tab tells the match page (<c>docs/replay-3d.md</c>, "What the page tells"): its
/// load for the tab's thin bar, its turns for the switch row's list and for the step sync with the table, and the player's
/// own "cannot" (a replay it does not read, no WebGL), on which the table stays as when the site is out of reach.
/// </summary>
public sealed partial class MatchViewModel
{
    private ReplayPageError? _replay3DFallback;
    private ReplayReadyMessage? _boardReady;
    private string? _boardReadyName;

    /// <summary>The board's page is loading the pack (its parts told by the player): the tab's thin bar shows.</summary>
    public bool Inline3DLoading => ShowInline3D && Inline3D is { IsLoadingPack: true };

    /// <summary>The share of the board's load done, 0 to 1.</summary>
    public double Inline3DProgress => Inline3D?.LoadProgress ?? 0;

    public string Inline3DLoadTip => Inline3D?.LoadTip ?? string.Empty;

    /// <summary>The board's turns (from the player's ready message) on the switch row; none with an older player.</summary>
    public IReadOnlyList<Replay3DTurnItem> Inline3DTurns => Inline3D?.TurnItems ?? [];

    public bool ShowInline3DTurns => ShowInline3D && Inline3D is { HasTurns: true, ShowPlayer: true };

    /// <summary>The board's turn now; picking one sends the board there.</summary>
    public Replay3DTurnItem? Inline3DTurn
    {
        get => Inline3D?.SelectedTurn;
        set
        {
            if (Inline3D is { } page && value is not null)
            {
                page.SelectedTurn = value;
            }
        }
    }

    /// <summary>The table's step for the board's step: one for one, or through the board's turns when the counts differ.</summary>
    internal int TableStep(int step) => ReplayBoardMap.ToTable(step, BoardReady(), TableTurns(), _page?.FrameCount ?? 0);

    /// <summary>The board's step for the table's step.</summary>
    internal int BoardStep(int frame) => ReplayBoardMap.ToBoard(frame, BoardReady(), TableTurns(), _page?.FrameCount ?? 0);

    /// <summary>The board's turns of the game on screen: told by its page now, or by the last page of this game.</summary>
    private ReplayReadyMessage? BoardReady() =>
        Inline3D?.Ready ?? (string.Equals(_boardReadyName, _replay3DName, StringComparison.Ordinal) ? _boardReady : null);

    private IReadOnlyList<ReplayTableTurn>? _tableTurns;

    private IReadOnlyList<ReplayTableTurn> TableTurns() =>
        _tableTurns ??= _page is { HasBattlegroundsSteps: true } page
            ? page.Timeline.Where(span => span.Phase is MatchPhase.Shop or MatchPhase.Combat)
                .GroupBy(span => span.Turn)
                .Select(g => new ReplayTableTurn(g.First().FirstFrame, g.Last().LastFrame, false, g.Key,
                    g.FirstOrDefault(span => span.Phase == MatchPhase.Combat)?.FirstFrame)).ToList()
            : _page?.Turns.Select(t => new ReplayTableTurn(t.FirstFrame, t.LastFrame, t.Mulligan)).ToList() ?? [];

    private void OnInline3DChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, Inline3D) || sender is not Replay3DViewModel page)
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(Replay3DViewModel.Error) when page.Error is ReplayPageError.ReplayUnsupported or ReplayPageError.WebGl:
                // The player cannot show this game here: the table stays, the switch says why and offers "Retry".
                _replay3DFallback = page.Error;
                _replay3DOffline = true;
                ++_inline3DLoad;
                Inline3D = null;
                Raise(nameof(Replay3DOfflineText));
                RaiseInline3D();
                break;
            case nameof(Replay3DViewModel.Ready) when page.Ready is { } ready:
                _boardReady = ready;
                _boardReadyName = page.Key;
                RaiseBoardPage();
                break;
            case nameof(Replay3DViewModel.IsLoadingPack) or nameof(Replay3DViewModel.LoadProgress) or nameof(Replay3DViewModel.LoadTip)
                or nameof(Replay3DViewModel.TurnItems) or nameof(Replay3DViewModel.HasTurns) or nameof(Replay3DViewModel.SelectedTurn)
                or nameof(Replay3DViewModel.ShowPlayer):
                RaiseBoardPage();
                break;
            case nameof(Replay3DViewModel.Step):
                // The fight badge follows the board's step as it follows the table's.
                MoveFightBadge();
                break;
        }
    }

    private void RaiseBoardPage()
    {
        Raise(nameof(Inline3DLoading));
        Raise(nameof(Inline3DProgress));
        Raise(nameof(Inline3DLoadTip));
        Raise(nameof(Inline3DTurns));
        Raise(nameof(ShowInline3DTurns));
        Raise(nameof(Inline3DTurn));
    }
}

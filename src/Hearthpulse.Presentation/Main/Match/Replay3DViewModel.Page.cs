#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay3D;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>An entry of the board's turn list on the switch row: its label and its steps.</summary>
public sealed record Replay3DTurnItem(string Label, int FirstStep, int LastStep)
{
    public override string ToString() => Label;
}

/// <summary>
/// What the player's page tells (<c>docs/replay-3d.md</c>, "What the page tells"; the player's <c>docs/player.md</c>,
/// "What the host hears"): its load, its turns, the card under the pointer and the error it stopped on. Every message but
/// the step is optional: an older player sends none, and the view is then as it was (the step taken as it is).
/// </summary>
public sealed partial class Replay3DViewModel
{
    private int _loaded;
    private int _total;
    private ReplayReadyMessage? _ready;
    private int? _pendingFrame;
    private IReadOnlyList<Replay3DTurnItem> _turnItems = [];
    private Replay3DTurnItem? _selectedTurn;
    private ReplayCardMessage? _hoverCard;
    private ReplayPageError? _error;
    private bool _canRedownload;
    private RelayCommand? _retry;
    private RelayCommand? _redownload;

    /// <summary>
    /// The page's message (<see cref="ReplayPageMessages.Read"/>): the step and turn on the board, the load, the turns,
    /// the card, the error. Anything else, or numbers out of range, is ignored; false then.
    /// </summary>
    public bool ReadPageMessage(string? json)
    {
        switch (ReplayPageMessages.Read(json))
        {
            case ReplayStepMessage step:
                _goTo = -1;
                Step = step.Step;
                Turn = step.Turn;
                FollowTurn(step.Step);
                return true;
            case ReplayProgressMessage progress:
                _loaded = progress.Loaded;
                _total = progress.Total;
                RaiseLoad();
                return true;
            case ReplayReadyMessage ready:
                var first = _ready is null;
                Ready = ready;
                if (first && StepOnReady is { } place && (_pendingFrame.HasValue || (_goTo < 0 && _step < 0)))
                {
                    // A round picked while the player was starting supersedes the frame in its original URL.
                    var frame = _pendingFrame;
                    _pendingFrame = null;
                    Seek(place(ready, frame), force: frame.HasValue);
                }

                return true;
            case ReplayCardMessage card:
                HoverCard = card.CardId is null ? null : card;
                return true;
            case ReplayErrorMessage error:
                Diag.Info($"3D replay: the player stopped on {error.Code} ({error.Detail})");
                _canRedownload = error.Code is ReplayPageError.PackBroken or ReplayPageError.PackVersion && CanRedownload();
                Error = error.Code;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// The board's step for the moment the page was opened at, once the page tells its steps (<c>hp-replay-ready</c>):
    /// the address had the table's step as it is when the board's steps were not known yet, and the two may differ.
    /// </summary>
    internal Func<ReplayReadyMessage, int?, int>? StepOnReady { get; init; }

    internal void GoToTableFrame(int frame, int step)
    {
        // A legacy player never sends ready and uses the table steps as they are.
        _pendingFrame = _ready is null ? frame : null;
        Seek(step, force: false);
    }

    /// <summary>Whether the pack can be fetched again (the site's, cached): a test or a render sets it.</summary>
    internal Func<bool>? Redownloadable { get; set; }

    private bool CanRedownload() => Redownloadable?.Invoke() ?? _server is { Site: not null, UsesSitePack: true };

    /// <summary>The pack is loading (<c>hp-replay-progress</c>): the tab's thin bar shows <see cref="LoadProgress"/>.</summary>
    public bool IsLoadingPack => _total > 0 && _ready is null && _error is null && ShowPlayer;

    /// <summary>The parts of the load done, 0 to 1.</summary>
    public double LoadProgress => _total <= 0 ? 0 : Math.Clamp((double)_loaded / _total, 0, 1);

    public string LoadTip => Loc.F("Replay3D.LoadingPart", _loaded, _total);

    /// <summary>The board's steps and turns (<c>hp-replay-ready</c>); null before it, and always with an older player.</summary>
    public ReplayReadyMessage? Ready
    {
        get => _ready;
        private set
        {
            if (Set(ref _ready, value))
            {
                TurnItems = value is null ? [] : value.Turns.Select(ItemOf).ToList();
                FollowTurn(_step);
                RaiseLoad();
            }
        }
    }

    /// <summary>The board's turn list for the switch row; empty until the page tells it.</summary>
    public IReadOnlyList<Replay3DTurnItem> TurnItems
    {
        get => _turnItems;
        private set
        {
            if (Set(ref _turnItems, value))
            {
                Raise(nameof(HasTurns));
            }
        }
    }

    public bool HasTurns => _turnItems.Count > 0;

    /// <summary>The turn on the board; picking one sends the board to its first step.</summary>
    public Replay3DTurnItem? SelectedTurn
    {
        get => _selectedTurn;
        set
        {
            if (value is null || ReferenceEquals(value, _selectedTurn))
            {
                return;
            }

            _selectedTurn = value;
            Raise();
            if (CurrentStep < value.FirstStep || CurrentStep > value.LastStep)
            {
                GoTo(value.FirstStep);
            }
        }
    }

    private void FollowTurn(int step)
    {
        var at = _turnItems.FirstOrDefault(t => step >= t.FirstStep && step <= t.LastStep);
        if (at is not null && !ReferenceEquals(at, _selectedTurn))
        {
            _selectedTurn = at;
            Raise(nameof(SelectedTurn));
        }
    }

    /// <summary>"Turn 3 · you", "Turn 3 · win" in Battlegrounds; the start and the end by name.</summary>
    private Replay3DTurnItem ItemOf(ReplayBoardTurn turn)
    {
        var label = turn.Kind switch
        {
            ReplayTurnKind.Start => Loc.T("Replay3D.Turn.Start"),
            ReplayTurnKind.End => Loc.T("Replay3D.Turn.End"),
            _ => (turn.Result, turn.Side) switch
            {
                (ReplayFightResult.Win, _) => Loc.F("Replay3D.Turn.With", turn.Turn, Loc.T("Replay3D.Turn.Win")),
                (ReplayFightResult.Loss, _) => Loc.F("Replay3D.Turn.With", turn.Turn, Loc.T("Replay3D.Turn.Loss")),
                (ReplayFightResult.Tie, _) => Loc.F("Replay3D.Turn.With", turn.Turn, Loc.T("Replay3D.Turn.Tie")),
                (_, "friendly") => Loc.F("Replay3D.Turn.With", turn.Turn, Loc.T("Replay3D.Turn.Friendly")),
                (_, "opposing") => Loc.F("Replay3D.Turn.With", turn.Turn, Loc.T("Replay3D.Turn.Opposing")),
                _ => Loc.F("Replay3D.Turn.Number", turn.Turn),
            },
        };
        return new Replay3DTurnItem(label, turn.FirstStep, turn.LastStep);
    }

    /// <summary>The card the pointer rests on in the board (<c>hp-replay-card</c>), for the app's own card tooltip.</summary>
    public ReplayCardMessage? HoverCard
    {
        get => _hoverCard;
        private set
        {
            if (Set(ref _hoverCard, value))
            {
                Raise(nameof(ShowCardTip));
                Raise(nameof(CardTipCard));
                Raise(nameof(CardTipBattlegrounds));
                Raise(nameof(CardTipOnRight));
            }
        }
    }

    public bool ShowCardTip => _hoverCard?.CardId is not null && ShowPlayer;

    /// <summary>The card's render (a Constructed card); null in Battlegrounds.</summary>
    public string? CardTipCard => _ready?.Battlegrounds == true ? null : _hoverCard?.CardId;

    /// <summary>The card's Battlegrounds render; null in Constructed.</summary>
    public string? CardTipBattlegrounds => _ready?.Battlegrounds == true ? _hoverCard?.CardId : null;

    /// <summary>The tooltip stands at the board's right edge for the leaderboard (on the left), else at its left edge.</summary>
    public bool CardTipOnRight => _hoverCard?.Zone == "leaderboard";

    /// <summary>The error the player stopped on (<c>hp-replay-error</c>); its notice stands in the page's place.</summary>
    public ReplayPageError? Error
    {
        get => _error;
        private set
        {
            if (Set(ref _error, value))
            {
                if (value is not null)
                {
                    HoverCard = null;
                }

                RaiseNotice();
            }
        }
    }

    public bool ShowError => _error is not null;

    /// <summary>"Download again": a broken pack or one of another version, when it is the site's (cached) pack.</summary>
    public bool ShowRedownload => _error is ReplayPageError.PackBroken or ReplayPageError.PackVersion && _canRedownload;

    // The keys written out whole: the key check finds each in the code.
    private static string ErrorTitle(ReplayPageError error) => Loc.T(error switch
    {
        ReplayPageError.PackMissing => "Replay3D.Error.PackMissing.Title",
        ReplayPageError.PackBroken => "Replay3D.Error.PackBroken.Title",
        ReplayPageError.PackVersion => "Replay3D.Error.PackVersion.Title",
        ReplayPageError.ReplayUnsupported => "Replay3D.Error.ReplayUnsupported.Title",
        ReplayPageError.WebGl => "Replay3D.Error.WebGl.Title",
        _ => "Replay3D.Error.Other.Title",
    });

    /// <summary>A broken or other-version pack of the player's own: it is built again, not downloaded.</summary>
    private string ErrorText(ReplayPageError error) => Loc.T((error, _canRedownload) switch
    {
        (ReplayPageError.PackMissing, _) => "Replay3D.Error.PackMissing.Text",
        (ReplayPageError.PackBroken, true) => "Replay3D.Error.PackBroken.Text",
        (ReplayPageError.PackBroken, false) => "Replay3D.Error.PackBroken.OwnText",
        (ReplayPageError.PackVersion, true) => "Replay3D.Error.PackVersion.Text",
        (ReplayPageError.PackVersion, false) => "Replay3D.Error.PackVersion.OwnText",
        (ReplayPageError.ReplayUnsupported, _) => "Replay3D.Error.ReplayUnsupported.Text",
        (ReplayPageError.WebGl, _) => "Replay3D.Error.WebGl.Text",
        _ => "Replay3D.Error.Other.Text",
    });

    /// <summary>The page opened again (at the step it was on), as the player stopped it.</summary>
    public RelayCommand Retry => _retry ??= new RelayCommand(Reload);

    /// <summary>The cached pack deleted, and the page opened again: the pack is fetched anew.</summary>
    public RelayCommand Redownload => _redownload ??= new RelayCommand(() => RedownloadAsync().Forget("3D replay pack download"));

    private async Task RedownloadAsync()
    {
        if (_server.Site is { } site)
        {
            await site.ForgetAsync().ConfigureAwait(true);
        }

        Reload();
    }

    private void Reload()
    {
        _loaded = 0;
        _total = 0;
        Status = string.Empty;
        Ready = null;
        Error = null;
        RaiseLoad();
    }

    private void RaiseLoad()
    {
        Raise(nameof(IsLoadingPack));
        Raise(nameof(LoadProgress));
        Raise(nameof(LoadTip));
    }
}

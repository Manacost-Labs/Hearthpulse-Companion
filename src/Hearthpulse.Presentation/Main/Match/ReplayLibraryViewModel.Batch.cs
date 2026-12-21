#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

public sealed partial class ReplayLibraryViewModel
{
    private IReadOnlyList<LibraryCard> _pendingBatch = [];
    private AccountSession? _batchSession;
    private string _batchText = string.Empty;
    private RelayCommand? _uploadAll;
    private RelayCommand? _confirmBatch;
    private RelayCommand? _cancelBatch;

    public bool ConfirmingBatch => _pendingBatch.Count > 0;
    public bool BatchRunning { get; private set; }
    public bool ShowBatch => ConfirmingBatch || BatchRunning;
    public bool ShowBatchAction => !_loading && !ShowBatch && !IsImported && Cards.Count > 0;
    public string BatchText { get => _batchText; private set => Set(ref _batchText, value); }

    public RelayCommand UploadAll => _uploadAll ??= new RelayCommand(AskBatch);
    public RelayCommand ConfirmBatch => _confirmBatch ??= new RelayCommand(StartBatch);
    public RelayCommand CancelBatch => _cancelBatch ??= new RelayCommand(() =>
    {
        DismissBatchQuestion();
        _owner.StopReplayUploads();
    });

    // A cached card can stay visible while the next filter is loading. Keep Cancel available throughout.
    private bool CurrentCard(LibraryCard card) => !_loading && _cardsTab == _tab && Cards.Contains(card);

    private void ActOnSite(object? value)
    {
        if (value is LibraryCard { SiteWork: SiteWork.Uploading, SiteCancel: { } cancel })
        {
            cancel.Cancel();
        }
        else if (value is LibraryCard { FileName: { } name, CanUpload: true, SiteWork: SiteWork.None } card && CurrentCard(card))
        {
            ClearStatus();
            if (card.OnSite)
            {
                Ask(card, Loc.T("Library.Site.ConfirmRemove"), Loc.T("Library.Site.ConfirmRemoveYes"),
                    () => _owner.RemoveLibraryCardFromSite(card, name), siteAction: true);
            }
            else
            {
                _owner.AskSiteUpload(card, name);
            }
        }
    }

    private void DisarmQuestions()
    {
        DismissBatchQuestion();
        foreach (var card in Cards)
        {
            if (card.PendingSiteAction)
            {
                card.DismissConfirmation();
            }
        }
    }

    internal void ConfirmCard(LibraryCard? card, bool inHeader)
    {
        if (card?.PendingConfirm is not { } action)
        {
            return;
        }

        // A match opened from the history, deck or search has its own header, independent of the current list.
        var needsVisibleCard = !inHeader && card.PendingSiteAction;
        card.DismissConfirmation();
        if (!needsVisibleCard || CurrentCard(card))
        {
            action();
        }
    }

    private void AskBatch()
    {
        if (!ShowBatchAction)
        {
            return;
        }

        ClearStatus();
        if (_owner.ReplayUploadSession is not { } session)
        {
            Failed(Loc.T("Library.Site.SignIn"));
            return;
        }

        // Snapshot what the player sees. A new search or tab cannot silently expand the confirmed set.
        var games = Cards.Where(c => c is { CanUpload: true, FileName: not null, OnSite: false, SiteWork: SiteWork.None })
            .DistinctBy(c => ReplayUploads.KeyOf(c.Shelf, c.FileName!), StringComparer.Ordinal).ToList();
        if (games.Count == 0)
        {
            Noted(Loc.T("Library.Batch.Empty"));
            return;
        }

        _pendingBatch = games;
        _batchSession = session;
        BatchText = Loc.F("Library.Batch.Question", games.Count);
        BatchChanged();
    }

    private void StartBatch()
    {
        if (_loading || !ConfirmingBatch || _batchSession is not { } session)
        {
            return;
        }

        var games = _pendingBatch;
        _pendingBatch = [];
        _batchSession = null;
        BatchRunning = true;
        BatchChanged();
        _owner.StartReplayUploads(games, session);
    }

    private void DismissBatchQuestion()
    {
        if (ConfirmingBatch)
        {
            _pendingBatch = [];
            _batchSession = null;
            BatchChanged();
        }
    }

    internal void BatchProgress(int index, int total) => BatchText = Loc.F("Library.Batch.Progress", index, total);

    internal void BatchFinished(int sent, int skipped, int failed, string? reason)
    {
        BatchRunning = false;
        BatchChanged();
        var summary = Loc.F("Library.Batch.Summary", sent, skipped, failed);
        if (reason is not null)
        {
            Noted(summary + " " + reason);
        }
        else if (failed > 0)
        {
            Failed(summary);
        }
        else
        {
            Succeeded(summary);
        }
    }

    private void BatchChanged()
    {
        Raise(nameof(ConfirmingBatch));
        Raise(nameof(BatchRunning));
        Raise(nameof(ShowBatch));
        Raise(nameof(ShowBatchAction));
    }
}

#if HEARTHPULSE_WPF
using Hearthpulse.App.Main.Match;
#else
using Hearthpulse.UI.Main.Match;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

public sealed partial class MainViewModel
{
    private Task _batchTask = Task.CompletedTask;
    private CancellationTokenSource? _batchStop;

    internal AccountSession? ReplayUploadSession => _account?.Session;

    public void StopReplayUploads() => _batchStop?.Cancel();

    internal void StartReplayUploads(IReadOnlyList<LibraryCard> games, AccountSession session)
    {
        _batchTask = RunReplayUploadsAsync(games, session);
        _batchTask.Forget("Replay uploads");
    }

    private async Task RunReplayUploadsAsync(IReadOnlyList<LibraryCard> games, AccountSession session)
    {
        using var stop = new CancellationTokenSource();
        _batchStop = stop;
        var sent = 0;
        var skipped = 0;
        var failed = 0;
        string? reason = null;

        // Reserve the whole selection before yielding, including games shown again on a different tab.
        var queue = games.Where(card => card.CanUpload && card.FileName is { } name && !card.OnSite
            && _siteUploads.Add(ReplayUploads.KeyOf(card.Shelf, name))).ToList();
        skipped = games.Count - queue.Count;
        try
        {
            if (_account is not { SignedIn: true } account || account.Session != session)
            {
                reason = Loc.T("Library.Site.SignIn");
                return;
            }

            Library.BatchProgress(0, queue.Count);
            var uploads = LibraryUploads;
            if (await Task.Run(uploads.ReadForWrite, stop.Token).ConfigureAwait(true) is not { } known)
            {
                reason = UploadError("LOCAL_READ");
                return;
            }

            var attempted = false;
            for (var i = 0; i < queue.Count; i++)
            {
                stop.Token.ThrowIfCancellationRequested();
                var card = queue[i];
                var name = card.FileName!;
                var key = ReplayUploads.KeyOf(card.Shelf, name);
                Library.BatchProgress(i + 1, queue.Count);
                if (known.TryGetValue(key, out var existing))
                {
                    ShowOnSite(key, existing.Url, card);
                    skipped++;
                    continue;
                }

                if (attempted)
                {
                    // The site also has a per-minute limit shared with the account routes.
                    await Task.Delay(TimeSpan.FromMilliseconds(1100), stop.Token).ConfigureAwait(true);
                }

                attempted = true;
                card.SiteCancel = stop;
                card.SiteWork = SiteWork.Uploading;
                try
                {
                    var (result, error) = await SendReplayAsync(card, name, account, session, batch: true, stop.Token).ConfigureAwait(true);
                    if (result is not null)
                    {
                        ShowOnSite(key, result.Url, card);
                        sent++;
                        if (error is not null)
                        {
                            reason = UploadError(error);
                            break;
                        }
                    }
                    else
                    {
                        failed++;
                        if (error is not ("UNREADABLE" or "TOO_LARGE" or "REFUSED"))
                        {
                            reason = UploadError(error);
                            break;
                        }
                    }
                }
                finally
                {
                    card.SiteCancel = null;
                    card.SiteWork = SiteWork.None;
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            reason = Loc.T("Library.Site.Cancelled");
        }
        catch (Exception ex)
        {
            Diag.Error("Replay batch interrupted", ex);
            failed++;
            reason = UploadError("SERVER_ERROR");
        }
        finally
        {
            foreach (var card in queue)
            {
                _siteUploads.Remove(ReplayUploads.KeyOf(card.Shelf, card.FileName!));
            }
            _batchStop = null;
            Library.BatchFinished(sent, skipped, failed, reason);
        }

        if (sent > 0 && _account?.Session == session)
        {
            await RefreshAccountCountsAsync().ConfigureAwait(true);
        }
    }
}

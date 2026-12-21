#if HEARTHPULSE_WPF
using Hearthpulse.App.Main.Match;
using Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Main.Match;
using Hearthpulse.UI.Overlay;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Stats;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

public sealed partial class MainViewModel
{
    /// <summary>
    /// Uploads under way by <see cref="ReplayUploads.KeyOf"/>: a game goes up once at a time, whether its library card
    /// (Recent or Saved, or a card built again for another tab) or the match page asked.
    /// </summary>
    private readonly HashSet<string> _siteUploads = new(StringComparer.Ordinal);

    private IReadOnlyDictionary<string, ReplayUploadResult> LibraryLinks()
    {
        var index = LibraryUploads.Current;
        if (!index.Readable)
        {
            Library.Failed(UploadError("LOCAL_READ"));
        }

        return index.Links;
    }

    /// <summary>The card's link on the site, from the uploads read once for the tab (only own games are uploaded).</summary>
    private static string SiteUrlOf(IReadOnlyDictionary<string, ReplayUploadResult> uploads, LibraryCard card) =>
        card is { CanUpload: true, FileName: { } name } && uploads.GetValueOrDefault(ReplayUploads.KeyOf(card.Shelf, name)) is { } upload
            ? upload.Url
            : string.Empty;

    /// <summary>
    /// Uploads the card's replay to the site (plan 2.2), after the confirmation in the card or the match header: the
    /// Share copy without the post-game part (<see cref="ReplayUpload"/>), with the account's sign-in. The link goes to
    /// the clipboard and its page opens in the browser. While it runs the button cancels it; a second upload of the game
    /// cannot start.
    /// </summary>
    internal void UploadLibraryCard(LibraryCard card, string name) => UploadLibraryCard(card, name, ReplayUploadSession);

    private void UploadLibraryCard(LibraryCard card, string name, AccountSession? session)
    {
        if (card.SiteWork != SiteWork.None)
        {
            return;
        }

        if (_siteUploads.Contains(ReplayUploads.KeyOf(card.Shelf, name)))
        {
            Library.Failed(Loc.T("Library.Site.Busy"));
            return;
        }

        _libraryAction = UploadAsync(card, name, session);
        _libraryAction.Forget("Replay upload");
    }

    /// <summary>The question before an upload (the link is public), answered in the card or in the match header.</summary>
    internal void AskSiteUpload(LibraryCard card, string name)
    {
        var session = ReplayUploadSession;
        var question = card.Game?.Mode == "Duos" ? "Library.Site.ConfirmUploadDuos" : "Library.Site.ConfirmUpload";
        ReplayLibraryViewModel.Ask(card, Loc.T(question), Loc.T("Library.Site.ConfirmUploadYes"), () =>
        {
            if (session is null || session != ReplayUploadSession)
            {
                Library.Failed(Loc.T("Library.Site.SignIn"));
                return;
            }

            UploadLibraryCard(card, name, session);
        }, siteAction: true);
    }

    /// <summary>
    /// The match page's "View in browser" (docs/web-replays.md): a game on the site opens at once; one not uploaded yet
    /// is asked about first, then goes up the library's way and opens when it is there. While it goes up the same button
    /// cancels it. Signed out, it says so before asking.
    /// </summary>
    internal void ViewLibraryCardInBrowser(LibraryCard card)
    {
        if (card is { SiteWork: SiteWork.Uploading, SiteCancel: { } cancel })
        {
            cancel.Cancel();
            return;
        }

        if (card is not { CanUpload: true, SiteWork: SiteWork.None, FileName: { } name })
        {
            return;
        }

        if (card.OnSite)
        {
            OpenLibraryCardOnSite(card);
            return;
        }

        _libraryAction = ViewInBrowserAsync(card, name);
        _libraryAction.Forget("Replay in the browser");
    }

    private async Task ViewInBrowserAsync(LibraryCard card, string name)
    {
        // The uploads file is the one record of what is on the site: a card built before it was read (or another card
        // of the same game that uploaded it) learns its link here instead of sending the game again.
        var uploads = LibraryUploads;
        var key = ReplayUploads.KeyOf(card.Shelf, name);
        if (await Task.Run(uploads.ReadForWrite).ConfigureAwait(true) is not { } known)
        {
            Library.Failed(UploadError("LOCAL_READ"));
            return;
        }

        if (known.TryGetValue(key, out var upload))
        {
            ShowOnSite(key, upload.Url, card);
            OpenLibraryCardOnSite(card);
            return;
        }

        if (_siteUploads.Contains(key))
        {
            Library.Failed(Loc.T("Library.Site.Busy"));
        }
        else if (_account is not { SignedIn: true })
        {
            Library.Failed(Loc.T("Library.Site.SignIn"));
        }
        else
        {
            AskSiteUpload(card, name);
        }
    }

    /// <summary>Every card of the game (<paramref name="key"/>) shows its link, or none: the library's and the match header's.</summary>
    private void ShowOnSite(string key, string url, LibraryCard card)
    {
        card.SiteUrl = url;
        foreach (var other in Library.AllCards.Append(_matchPage?.HeaderCard))
        {
            if (other is { FileName: { } file } && other != card && ReplayUploads.KeyOf(other.Shelf, file) == key)
            {
                other.SiteUrl = url;
            }
        }
    }

    private async Task UploadAsync(LibraryCard card, string name, AccountSession? session)
    {
        if (!card.CanUpload || card.OnSite || card.SiteWork != SiteWork.None || card.FileName != name)
        {
            return;
        }

        if (_account is not { SignedIn: true } account)
        {
            Library.Failed(Loc.T("Library.Site.SignIn"));
            return;
        }

        var key = ReplayUploads.KeyOf(card.Shelf, name);
        if (!_siteUploads.Add(key))
        {
            Library.Failed(Loc.T("Library.Site.Busy"));
            return;
        }

        using var cancel = new CancellationTokenSource();
        card.SiteCancel = cancel;
        card.SiteWork = SiteWork.Uploading;
        try
        {
            // The question may outlive another card or a whole batch. Read only after reserving this key.
            if (await Task.Run(LibraryUploads.ReadForWrite, cancel.Token).ConfigureAwait(true) is not { } known)
            {
                Library.Failed(UploadError("LOCAL_READ"));
                return;
            }

            if (known.TryGetValue(key, out var upload))
            {
                ShowOnSite(key, upload.Url, card);
                OpenLibraryCardOnSite(card);
                return;
            }

            var (result, error) = await SendReplayAsync(card, name, account, session, batch: false, cancel.Token).ConfigureAwait(true);
            if (result is null)
            {
                Library.Failed(error == "UNREADABLE" ? Loc.T("Library.ShareFailed") : UploadError(error));
                return;
            }

            ShowOnSite(key, result.Url, card);
            // The page opens in the browser as well (the link is on the clipboard too): only https on the site's host.
            Library.Uploaded(result.Url, opened: account.OpenSiteLink(result.Url));
            if (error is not null)
            {
                Library.Failed(UploadError(error));
            }

            await RefreshAccountCountsAsync().ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Library.Failed(Loc.T("Library.Site.Cancelled"));
        }
        finally
        {
            _siteUploads.Remove(key);
            card.SiteCancel = null;
            card.SiteWork = SiteWork.None;
        }
    }

    private static string UploadError(string? error) =>
        Loc.Or("Library.Site.Error." + error, Loc.T("Library.Site.Error.SERVER_ERROR"));

    // One filter and one profile-link policy for both upload entry points. Only a batch retries lost responses.
    private async Task<(ReplayUploadResult? Result, string? Error)> SendReplayAsync(
        LibraryCard card, string name, AccountService account, AccountSession? session, bool batch, CancellationToken cancellationToken)
    {
        var cards = _cards;
        var files = LibraryFiles;
        var uploads = LibraryUploads;
        var shelf = card.Shelf;
        var body = await Task.Run(() => files.Load(shelf, name) is { } text && ReplayUpload.Prepare(text, cards) is { } upload
            ? ReplayUpload.Encode(upload)
            : null, cancellationToken).ConfigureAwait(true);
        if (body is null)
        {
            return (null, "UNREADABLE");
        }

        // The profile id derives from the start time. A player who disabled profile uploads never sends it.
        var gameId = Settings.UploadGamesToProfile && card.HistoryKey is { } historyKey
            && _libraryGames.Concat(_recentGames ?? []).FirstOrDefault(g => g.Key == historyKey) is { } record
            ? ProfileEvents.ProfileGameId(record)
            : null;
        Guid? retryId = batch ? Guid.NewGuid() : null;
        for (var attempt = 0; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_account != account || account.Session != session || (gameId is not null && !Settings.UploadGamesToProfile))
            {
                return (null, "SIGNED_OUT");
            }

            var response = await account.UploadReplayForSessionAsync(body, gameId, session, retryId, cancellationToken).ConfigureAwait(true);
            if (response.Result is { } result)
            {
                // Acknowledged by the server: preserve the delete token even if Cancel was pressed in the meantime.
                var key = ReplayUploads.KeyOf(shelf, name);
                return await Task.Run(() => uploads.Set(key, result), CancellationToken.None).ConfigureAwait(true)
                    ? response
                    : (result, "LOCAL_WRITE");
            }
            if (!batch || attempt >= 2 || response.Error is not ("SERVER_ERROR" or "OFFLINE"))
            {
                return response;
            }

            var delay = TimeSpan.FromSeconds(1 << attempt);
            var refresh = account.ReplayRefreshDelay;
            await Task.Delay(refresh > delay ? refresh : delay, cancellationToken).ConfigureAwait(true);
        }
    }

    /// <summary>Deletes the card's replay from the site with the token its upload handed out.</summary>
    internal void RemoveLibraryCardFromSite(LibraryCard card, string name)
    {
        if (card.SiteWork != SiteWork.None)
        {
            return;
        }

        _libraryAction = RemoveFromSiteAsync(card, name);
        _libraryAction.Forget("Replay removal from the site");
    }

    private async Task RemoveFromSiteAsync(LibraryCard card, string name)
    {
        if (card.SiteWork != SiteWork.None || _account is not { } account)
        {
            return;
        }

        var key = ReplayUploads.KeyOf(card.Shelf, name);
        if (!_siteUploads.Add(key))
        {
            Library.Failed(Loc.T("Library.Site.Busy"));
            return;
        }

        card.SiteWork = SiteWork.Removing;
        try
        {
            var uploads = LibraryUploads;
            if (await Task.Run(uploads.ReadForWrite).ConfigureAwait(true) is not { } known)
            {
                Library.Failed(UploadError("LOCAL_READ"));
                return;
            }

            if (!known.TryGetValue(key, out var upload) || upload.Url != card.SiteUrl)
            {
                // A missing token is not proof of deletion. Never delete a replacement link on old consent.
                Library.Failed(UploadError("LOCAL_READ"));
                return;
            }

            var error = await account.DeleteReplayAsync(upload.Id, upload.DeleteToken).ConfigureAwait(true);
            if (error is not (null or "NOT_FOUND"))
            {
                // Still on the site: the link and the token stay, so the delete can be tried again.
                Library.Failed(Loc.Or("Library.Site.DeleteError." + error, Loc.T("Library.Site.DeleteError.SERVER_ERROR")));
                return;
            }

            var saved = await Task.Run(() => uploads.Remove(key, upload)).ConfigureAwait(true);
            ShowOnSite(key, uploads.Current.Links.GetValueOrDefault(key)?.Url ?? string.Empty, card);
            if (!saved)
            {
                Library.Failed(UploadError("LOCAL_DELETE"));
                return;
            }

            Library.Succeeded(Loc.T(error is null ? "Library.Site.Removed" : "Library.Site.Gone"));
            await RefreshAccountCountsAsync().ConfigureAwait(true);
        }
        finally
        {
            _siteUploads.Remove(key);
            card.SiteWork = SiteWork.None;
        }
    }

    internal void ShareLibraryCard(LibraryCard card, string name)
    {
        _libraryAction = ShareAsync(card.Shelf, name);
        _libraryAction.Forget("Replay share");
    }

    private async Task ShareAsync(ReplayShelf shelf, string name)
    {
        var cards = _cards;
        var files = LibraryFiles;
        Library.Noted(Loc.T("Library.Sharing"));
        var path = await Task.Run(() => files.ShareCopy(shelf, name, cards)).ConfigureAwait(true);
        if (path is null)
        {
            Library.Failed(Loc.T("Library.ShareFailed"));
        }
        else
        {
            Library.RequestShare(path);
        }
    }
}

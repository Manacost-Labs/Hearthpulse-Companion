using System.IO.Compression;
using System.Net;
using System.Text;
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Match;

namespace Hearthpulse.Tests;

public sealed partial class ReplayUploadTests
{
    [Fact]
    public async Task Bulk_upload_confirms_the_visible_games_once_skips_imports_and_never_opens_tabs()
    {
        var site = new FakeReplaySite { ReplayUrl = "https://site.test/replay/abcDEF1234" };
        var (vm, uploads, name) = await LibraryAsync(site);
        var library = vm.Library;
        var copied = new List<string>();
        library.CopyLinkRequested += copied.Add;
        var game = new LibraryCard(ReplayShelf.Recent, name, null, false) { HasReplay = true };
        var another = new LibraryCard(ReplayShelf.Saved, name, "same-history-key", false) { HasReplay = true };
        var imported = new LibraryCard(ReplayShelf.Imported, "guest.hpr", null, false) { HasReplay = true };
        var existing = new LibraryCard(ReplayShelf.Recent, "existing.hpr", null, false) { HasReplay = true };
        uploads.Set(ReplayUploads.KeyOf(existing.Shelf, existing.FileName!), new ReplayUploadResult("already123", site.ReplayUrl, "saved"));
        library.SetCards([game, another, imported, existing]);
        library.UploadAll.Execute(null);
        Assert.True(library.ConfirmingBatch);
        Assert.Empty(site.Posts);
        library.CancelBatch.Execute(null);
        Assert.False(library.ConfirmingBatch);
        library.UploadAll.Execute(null);
        library.ConfirmBatch.Execute(null);
        await vm.LibraryIdleAsync();

        Assert.Single(site.Posts);
        Assert.True(game.OnSite);
        Assert.True(another.OnSite);
        Assert.False(imported.OnSite);
        Assert.Empty(copied);
        Assert.Empty(_opened);
        Assert.Equal("saved", uploads.Get(ReplayUploads.KeyOf(existing.Shelf, existing.FileName!))?.DeleteToken);
        Assert.False(library.BatchRunning);
    }

    [Fact]
    public async Task Bulk_upload_retries_a_transient_failure_with_the_same_id_and_remembers_it()
    {
        var site = new FakeReplaySite { FailFirst = true };
        var (vm, uploads, name) = await LibraryAsync(site);
        var game = new LibraryCard(ReplayShelf.Recent, name, null, false) { HasReplay = true };
        vm.Library.SetCards([game]);
        vm.Library.UploadAll.Execute(null);
        vm.Library.ConfirmBatch.Execute(null);
        await vm.LibraryIdleAsync();
        Assert.Equal(2, site.Posts.Count);
        Assert.Equal(site.Posts[0].Body, site.Posts[1].Body);
        using var request = System.Text.Json.JsonDocument.Parse(site.Posts[0].Body);
        Assert.True(request.RootElement.GetProperty("retryId").TryGetGuid(out _));
        Assert.NotNull(uploads.Get(ReplayUploads.KeyOf(game.Shelf, name)));
    }

    [Fact]
    public async Task Cancelling_a_batch_stops_the_current_request_and_does_not_send_the_next_game()
    {
        var site = new FakeReplaySite { Hold = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var (vm, uploads, name) = await LibraryAsync(site);
        var next = vm.LibraryFiles.Recent.Save("20261101130000|me#1|GT_RANKED", ReplayImportTests.Constructed())!;
        var first = new LibraryCard(ReplayShelf.Recent, name, null, false) { HasReplay = true };
        var second = new LibraryCard(ReplayShelf.Recent, next, null, false) { HasReplay = true };
        vm.Library.SetCards([first, second]);
        vm.Library.UploadAll.Execute(null);
        vm.Library.ConfirmBatch.Execute(null);
        await site.Reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(vm.Library.BatchRunning);
        vm.UploadLibraryCard(second, next);
        vm.Library.CancelBatch.Execute(null);
        await vm.LibraryIdleAsync();
        Assert.Single(site.Posts);
        Assert.Empty(uploads.All());
        Assert.False(vm.Library.BatchRunning);
        Assert.Equal(SiteWork.None, first.SiteWork);
    }

    [Fact]
    public async Task Changing_the_filter_dismisses_the_pending_batch_confirmation()
    {
        var site = new FakeReplaySite();
        var (vm, _, name) = await LibraryAsync(site);
        vm.Library.SetCards([new LibraryCard(ReplayShelf.Recent, name, null, false) { HasReplay = true }]);
        vm.Library.UploadAll.Execute(null);
        vm.Library.Search = "no such game";
        vm.Library.ConfirmBatch.Execute(null);
        await vm.LibraryIdleAsync();
        Assert.False(vm.Library.ConfirmingBatch);
        Assert.Empty(site.Posts);
    }

    [Fact]
    public async Task A_sign_out_after_confirming_the_selection_never_authorizes_a_new_upload()
    {
        var site = new FakeReplaySite();
        var (vm, _, name) = await LibraryAsync(site);
        var account = await SignedInAsync(site);
        vm.AttachAccount(account);
        vm.Library.SetCards([new LibraryCard(ReplayShelf.Recent, name, null, false) { HasReplay = true }]);
        vm.Library.UploadAll.Execute(null);
        await account.SignOutAsync();
        vm.Library.ConfirmBatch.Execute(null);
        await vm.LibraryIdleAsync();
        Assert.Empty(site.Posts);
        Assert.False(vm.Library.BatchRunning);
        Assert.Contains(Loc.T("Library.Site.SignIn"), vm.Library.Status, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(429, "RATE_LIMITED")]
    [InlineData(409, "QUOTA_EXCEEDED")]
    public async Task A_site_limit_stops_the_batch_without_retrying_or_sending_the_next_game(int status, string error)
    {
        var site = new FakeReplaySite { UploadStatus = status };
        var (vm, _, name) = await LibraryAsync(site);
        var next = vm.LibraryFiles.Recent.Save("20261101130000|me#1|GT_RANKED", ReplayImportTests.Constructed())!;
        vm.Library.SetCards([
            new LibraryCard(ReplayShelf.Recent, name, null, false) { HasReplay = true },
            new LibraryCard(ReplayShelf.Recent, next, null, false) { HasReplay = true },
        ]);
        vm.Library.UploadAll.Execute(null);
        vm.Library.ConfirmBatch.Execute(null);
        await vm.LibraryIdleAsync();
        Assert.Single(site.Posts);
        Assert.False(vm.Library.BatchRunning);
        Assert.Contains(Loc.T("Library.Site.Error." + error), vm.Library.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_damaged_link_store_is_preserved_and_stops_the_batch_before_upload()
    {
        var site = new FakeReplaySite();
        var (vm, uploads, name) = await LibraryAsync(site);
        var path = Path.Combine(_dir, "uploads.json");
        await File.WriteAllTextAsync(path, "{broken");
        vm.Library.SetCards([new LibraryCard(ReplayShelf.Recent, name, null, false) { HasReplay = true }]);
        vm.Library.UploadAll.Execute(null);
        vm.Library.ConfirmBatch.Execute(null);
        await vm.LibraryIdleAsync();
        Assert.Empty(site.Posts);
        Assert.Contains(Loc.T("Library.Site.Error.LOCAL_READ"), vm.Library.Status, StringComparison.Ordinal);
        Assert.False(uploads.Set("game", new ReplayUploadResult("abcDEF1234", SiteReplay, "token")));
        Assert.Equal("{broken", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task A_failed_local_write_after_an_acknowledged_upload_stops_the_queue_but_keeps_the_link_on_screen()
    {
        var site = new FakeReplaySite { Hold = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var (vm, _, name) = await LibraryAsync(site);
        var next = vm.LibraryFiles.Recent.Save("20261101130000|me#1|GT_RANKED", ReplayImportTests.Constructed())!;
        var first = new LibraryCard(ReplayShelf.Recent, name, null, false) { HasReplay = true };
        vm.Library.SetCards([first, new LibraryCard(ReplayShelf.Recent, next, null, false) { HasReplay = true }]);
        vm.Library.UploadAll.Execute(null);
        vm.Library.ConfirmBatch.Execute(null);
        await site.Reached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Directory.CreateDirectory(Path.Combine(_dir, "uploads.json"));
        site.Hold.SetResult();
        await vm.LibraryIdleAsync();
        Assert.Single(site.Posts);
        Assert.True(first.OnSite);
        Assert.Contains(Loc.T("Library.Site.Error.LOCAL_WRITE"), vm.Library.Status, StringComparison.Ordinal);
        Assert.False(vm.Library.BatchRunning);

        // A successful POST already has a usable delete token, even before local storage recovers.
        Directory.Delete(Path.Combine(_dir, "uploads.json"));
        vm.RemoveLibraryCardFromSite(first, name);
        await vm.LibraryIdleAsync();
        Assert.Single(site.Deletes);
        Assert.False(first.OnSite);
        Assert.Single(site.Posts);
    }
}

using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.UI.Main.Match;

namespace Hearthpulse.Tests;

public sealed partial class ReplayUploadTests
{
    [Fact]
    public async Task A_starred_import_cannot_be_published_even_after_the_original_is_gone_and_the_app_restarts()
    {
        var site = new FakeReplaySite();
        var (vm, _, _) = await LibraryAsync(site);
        var path = Path.Combine(_dir, "guest.hpr");
        ReplayImportTests.Write(path, ReplayImportTests.Constructed());
        var name = Assert.Single(vm.LibraryFiles.Import(path, CardDb.Empty).Added);
        Assert.True(vm.LibraryFiles.Star(ReplayShelf.Imported, name));
        Assert.True(vm.LibraryFiles.DeleteImported(name));

        var (again, _, _) = await LibraryAsync(site);
        var library = again.Library;
        library.SetTab.Execute("Saved");
        await again.LibraryIdleAsync();
        var card = Assert.Single(library.Cards);
        Assert.Equal(name, card.FileName);
        Assert.True(card.HasReplay);
        Assert.False(card.CanUpload);
        library.SiteAction.Execute(card);
        again.ViewLibraryCardInBrowser(card);
        await again.LibraryIdleAsync();
        Assert.False(card.Confirming);
        library.UploadAll.Execute(null);
        Assert.False(library.ConfirmingBatch);
        Assert.Empty(site.Posts);
        Assert.Empty(_opened);
    }

    [Fact]
    public async Task A_saved_duos_game_outside_the_recent_list_keeps_its_owner_and_partner_disclosure()
    {
        Directory.CreateDirectory(_dir);
        var history = TestHistory.At(Path.Combine(_dir, "h.db"));
        var site = new FakeReplaySite();
        var (vm, _, _) = await LibraryAsync(site, history);
        const string key = "20261101120000|me#1|GT_BATTLEGROUNDS_DUO";
        var start = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Local);
        var header = new ReplayHeader { Summary = new ReplaySummary { Mode = "Duos" } };
        var text = ReplayFile.WriteBattlegrounds(header, new BattlegroundsReplayData(), ["T 1 0"]);
        var name = vm.LibraryFiles.Recent.Save(key, text)!;
        Assert.True(history.Add(new GameRecord
        {
            Key = key, StartedAt = start, EndedAt = start.AddMinutes(22), Mode = "Duos",
            GameType = "GT_BATTLEGROUNDS_DUO", Result = "Win", Placement = 1, Replay = name,
        }));
        Assert.True(vm.LibraryFiles.Star(ReplayShelf.Recent, name));
        vm.LibraryFiles.Recent.Delete(name);
        vm.Library.SetTab.Execute("Saved");
        await vm.LibraryIdleAsync();
        var card = Assert.Single(vm.Library.Cards);
        Assert.Equal(key, card.HistoryKey);
        Assert.True(card.CanUpload);
        vm.Library.SiteAction.Execute(card);
        Assert.Equal(Loc.T("Library.Site.ConfirmUploadDuos"), card.ConfirmText);
        Assert.Empty(site.Posts);
    }

    [Fact]
    public async Task The_previous_filter_cannot_be_approved_while_a_shelf_is_loading()
    {
        var site = new FakeReplaySite();
        var (vm, _, name) = await LibraryAsync(site);
        var library = vm.Library;
        library.SetCards([new LibraryCard(ReplayShelf.Recent, name, null, false)]);
        library.UploadAll.Execute(null);
        Assert.True(library.ConfirmingBatch);
        library.BeginLoading();
        Assert.False(library.ConfirmingBatch);
        Assert.False(library.ShowBatchAction);
        library.UploadAll.Execute(null);
        library.ConfirmBatch.Execute(null);
        await vm.LibraryIdleAsync();
        Assert.Empty(site.Posts);
        library.SetCards([new LibraryCard(ReplayShelf.Recent, name, null, false)]);
        Assert.True(library.ShowBatchAction);
    }

    [Fact]
    public async Task A_batch_clears_an_older_single_upload_question_and_stale_cards_cannot_replace_the_link()
    {
        var site = new FakeReplaySite { ReplayUrl = SiteReplay };
        var (vm, uploads, name) = await LibraryAsync(site);
        var library = vm.Library;
        var card = new LibraryCard(ReplayShelf.Recent, name, null, false);
        var stale = new LibraryCard(ReplayShelf.Recent, name, null, false);
        library.SetCards([card]);
        library.SiteAction.Execute(card);
        vm.MatchPage.SetReplay(name, stale, null);
        vm.MatchPage.ViewHeaderInBrowser.Execute(null);
        await vm.LibraryIdleAsync();
        Assert.True(stale.Confirming);
        Assert.True(card.Confirming);
        library.UploadAll.Execute(null);
        library.ConfirmBatch.Execute(null);
        await vm.LibraryIdleAsync();
        Assert.Single(site.Posts);
        Assert.False(card.Confirming);
        library.Confirm.Execute(card);
        vm.MatchPage.ConfirmHeader.Execute(null);
        await vm.LibraryIdleAsync();
        Assert.Equal(SiteReplay, stale.SiteUrl);
        Assert.Single(site.Posts);
        Assert.Equal("token-1", uploads.Get(ReplayUploads.KeyOf(card.Shelf, name))?.DeleteToken);
    }

    [Fact]
    public async Task An_unreadable_link_store_blocks_single_upload_browser_and_removal_without_hiding_links()
    {
        var site = new FakeReplaySite();
        var (vm, _, name) = await LibraryAsync(site);
        var card = new LibraryCard(ReplayShelf.Recent, name, null, false);
        var path = Path.Combine(_dir, "uploads.json");
        await File.WriteAllTextAsync(path, "{broken");
        vm.ViewLibraryCardInBrowser(card);
        await vm.LibraryIdleAsync();
        Assert.False(card.Confirming);
        Assert.Equal(Loc.T("Library.Site.Error.LOCAL_READ"), vm.Library.Status);
        vm.UploadLibraryCard(card, name);
        await vm.LibraryIdleAsync();
        Assert.Empty(site.Posts);
        card.SiteUrl = SiteReplay;
        vm.RemoveLibraryCardFromSite(card, name);
        await vm.LibraryIdleAsync();
        Assert.Equal(SiteReplay, card.SiteUrl);
        Assert.Empty(site.Deletes);
        Assert.Equal("{broken", await File.ReadAllTextAsync(path));
    }
}

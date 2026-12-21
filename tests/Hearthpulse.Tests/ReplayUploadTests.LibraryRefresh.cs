using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Match;
using Microsoft.Data.Sqlite;

namespace Hearthpulse.Tests;

public sealed partial class ReplayUploadTests
{
    private sealed class DelayedHistory : BackgroundWork
    {
        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async Task<T> RunAsync<T>(Func<T> work)
        {
            await Continue.Task;
            return work();
        }
    }

    private static string StarDuo(ReplayLibrary files, HistoryStore history, string minute)
    {
        var key = $"2026110112{minute}00|me#1|GT_BATTLEGROUNDS_DUO";
        var header = new ReplayHeader { Summary = new ReplaySummary { Mode = "Duos" } };
        var name = files.Recent.Save(key, ReplayFile.WriteBattlegrounds(header, new BattlegroundsReplayData(), ["T 1 0"]))!;
        var start = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Local);
        Assert.True(history.Add(new GameRecord
        {
            Key = key, StartedAt = start, EndedAt = start.AddMinutes(22), Mode = "Duos",
            GameType = "GT_BATTLEGROUNDS_DUO", Result = "Win", Placement = 1, Replay = name,
        }));
        Assert.True(files.Star(ReplayShelf.Recent, name));
        return name;
    }

    [Theory]
    [InlineData("batch")]
    [InlineData("single")]
    [InlineData("during-load")]
    public async Task Changing_mode_while_waiting_for_the_first_history_read_disarms_the_old_list_immediately(string trigger)
    {
        var site = new FakeReplaySite();
        var account = await SignedInAsync(site);
        var history = TestHistory.At(Path.Combine(_dir, "h.db"));
        var gate = new DelayedHistory();
        var files = new ReplayLibrary(new ReplayStore(Path.Combine(_dir, "replays")), Path.Combine(_dir, "saved"), Path.Combine(_dir, "imported"));
        var vm = new MainViewModel(history, new AppSettings(), TestDataFolder.App)
        {
            LibraryFiles = files, Background = gate, LibraryUploads = new ReplayUploads(Path.Combine(_dir, "uploads.json")),
        };
        vm.AttachAccount(account);
        StarDuo(files, history, "00");
        var library = vm.Library;
        library.SetTab.Execute("Saved");
        await vm.LibraryIdleAsync();
        var card = Assert.Single(library.Cards);
        if (trigger == "batch")
        {
            library.UploadAll.Execute(null);
            Assert.True(library.ConfirmingBatch);
        }
        else if (trigger == "single")
        {
            library.SiteAction.Execute(card);
            Assert.True(card.Confirming);
        }

        try
        {
            vm.SetHistoryFilter.Execute("Ranked");
            Assert.False(library.ConfirmingBatch);
            if (trigger == "during-load")
            {
                library.SiteAction.Execute(card);
            }
            else if (trigger == "batch")
            {
                library.UploadAll.Execute(null);
                library.ConfirmBatch.Execute(null);
            }

            var asked = card.Confirming;
            library.Confirm.Execute(card);
            await vm.LibraryIdleAsync();
            Assert.Empty(site.Posts);
            Assert.False(asked);
        }
        finally
        {
            gate.Continue.TrySetResult();
            await vm.RefreshAsync();
            await vm.LibraryIdleAsync();
        }

        Assert.False(library.IsLoadingEmpty);
        Assert.Empty(library.Cards);
    }

    [Fact]
    public async Task A_broken_index_preserves_known_links_when_the_shelf_is_rebuilt()
    {
        var site = new FakeReplaySite();
        var (vm, uploads, name) = await MatchPageAsync(site);
        Assert.True(vm.LibraryFiles.Star(ReplayShelf.Recent, name));
        var key = ReplayUploads.KeyOf(ReplayShelf.Saved, name);
        Assert.True(uploads.Set(key, new ReplayUploadResult("abcDEF1234", SiteReplay, "token")));
        vm.Library.SetTab.Execute("Saved");
        await vm.LibraryIdleAsync();
        var first = Assert.Single(vm.Library.Cards);
        Assert.Equal(SiteReplay, first.SiteUrl);

        await File.WriteAllTextAsync(Path.Combine(_dir, "uploads.json"), "{bad");
        vm.Library.SetTab.Execute("Recent");
        await vm.LibraryIdleAsync();
        vm.Library.SetTab.Execute("Saved");
        await vm.LibraryIdleAsync();
        var other = Assert.Single(vm.Library.Cards);
        Assert.NotSame(first, other);
        Assert.Equal(SiteReplay, other.SiteUrl);
        Assert.Equal(Loc.T("Library.Site.Error.LOCAL_READ"), vm.Library.Status);
        Assert.Equal(SiteReplay, uploads.Get(key)?.Url);
        Assert.Null(uploads.ReadForWrite());
        Assert.Empty(site.Posts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Removing_a_link_needs_the_token_of_that_exact_publication(bool replaced)
    {
        var site = new FakeReplaySite();
        var (vm, uploads, name) = await LibraryAsync(site);
        var card = new LibraryCard(ReplayShelf.Recent, name, null, false) { SiteUrl = SiteReplay };
        if (replaced)
        {
            Assert.True(uploads.Set(ReplayUploads.KeyOf(card.Shelf, name),
                new ReplayUploadResult("ZZZ1234567", "https://site.test/replay/ZZZ1234567", "new-token")));
        }

        vm.RemoveLibraryCardFromSite(card, name);
        await vm.LibraryIdleAsync();
        Assert.Empty(site.Deletes);
        Assert.Equal(SiteReplay, card.SiteUrl);
        Assert.Equal(Loc.T("Library.Site.Error.LOCAL_READ"), vm.Library.Status);
    }

    [Fact]
    public async Task A_bad_history_date_leaves_the_other_starred_games_available_without_granting_ownership()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "h.db");
        var history = TestHistory.At(path);
        var (vm, _, _) = await LibraryAsync(new FakeReplaySite(), history);
        var good = StarDuo(vm.LibraryFiles, history, "01");
        var bad = StarDuo(vm.LibraryFiles, history, "02");
        using (var db = new SqliteConnection("Data Source=" + path))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE games SET ended_at = 'bad' WHERE replay = $file";
            command.Parameters.AddWithValue("$file", bad);
            Assert.Equal(1, command.ExecuteNonQuery());
        }

        vm.Library.SetTab.Execute("Saved");
        await vm.LibraryIdleAsync();
        Assert.False(vm.Library.IsLoadingEmpty);
        Assert.True(Assert.Single(vm.Library.Cards, c => c.FileName == good).CanUpload);
        Assert.False(Assert.Single(vm.Library.Cards, c => c.FileName == bad).CanUpload);
    }

    [Fact]
    public async Task Filtering_out_a_card_then_clearing_the_filter_requires_fresh_consent()
    {
        var site = new FakeReplaySite();
        var (vm, _, name) = await LibraryAsync(site);
        var library = vm.Library;
        var card = new LibraryCard(ReplayShelf.Recent, name, null, false) { HasReplay = true };
        library.SetCards([card]);
        library.SiteAction.Execute(card);
        Assert.True(card.Confirming);
        library.Search = "___other-game___";
        Assert.Empty(library.Cards);
        library.SiteAction.Execute(card);
        library.ClearSearch.Execute(null);
        library.Confirm.Execute(card);
        await vm.LibraryIdleAsync();
        Assert.Empty(site.Posts);
        Assert.False(card.Confirming);
        library.SiteAction.Execute(card);
        Assert.True(card.Confirming);
        library.Confirm.Execute(card);
        await vm.LibraryIdleAsync();
        Assert.Single(site.Posts);
    }

    [Fact]
    public void An_unreadable_row_is_not_the_end_of_an_upload_page()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "page.db");
        var history = TestHistory.At(path);
        var files = new ReplayLibrary(new ReplayStore(Path.Combine(_dir, "replays")), Path.Combine(_dir, "saved"), Path.Combine(_dir, "imported"));
        var first = StarDuo(files, history, "01");
        var bad = StarDuo(files, history, "02");
        var last = StarDuo(files, history, "03");
        using (var db = new SqliteConnection("Data Source=" + path))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "UPDATE games SET ended_at = 'bad' WHERE replay = $file";
            command.Parameters.AddWithValue("$file", bad);
            Assert.Equal(1, command.ExecuteNonQuery());
        }

        var games = history.PageForUpload(0, 2);
        Assert.Equal([first, last], games.Select(g => g.Replay));
        Assert.Empty(history.PageForUpload(games[^1].Id, 2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pending_change_never_overwrites_a_newer_publication_in_another_process(bool deleted)
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "uploads.json");
        var uploads = new ReplayUploads(path);
        var other = new ReplayUploads(path);
        var one = new ReplayUploadResult("abcDEF1234", SiteReplay, "token");
        var two = new ReplayUploadResult("ZZZ1234567", "https://site.test/replay/ZZZ1234567", "new-token");
        const string key = "games/one.hpr";
        if (deleted)
        {
            Assert.True(uploads.Set(key, one));
            File.Delete(path);
        }

        Directory.CreateDirectory(path);
        Assert.False(uploads.Set(key, deleted ? null : one));
        Directory.Delete(path);
        Assert.True(other.Set(key, two));
        Assert.True(uploads.Set("games/other.hpr", one));
        Assert.Equal(two, new ReplayUploads(path).Get(key));
        if (!deleted)
        {
            Assert.Equal(one, uploads.Get(key));
            Assert.True(uploads.Set(key, null));
        }

        Assert.Equal(two, uploads.Get(key));
        Assert.Equal(two, other.Get(key));
        Assert.Equal(one, other.Get("games/other.hpr"));
    }

    [Fact]
    public void A_delete_acknowledged_after_a_refresh_preserves_the_replacement_link()
    {
        var path = Path.Combine(_dir, "uploads.json");
        var first = new ReplayUploads(path);
        var second = new ReplayUploads(path);
        var one = new ReplayUploadResult("abcDEF1234", SiteReplay, "token");
        var two = new ReplayUploadResult("ZZZ1234567", "https://site.test/replay/ZZZ1234567", "new-token");
        const string key = "games/one.hpr";
        Assert.True(first.Set(key, one));
        Assert.True(second.Remove(key, one));
        Assert.True(second.Set(key, two));
        Assert.Equal(two, first.Get(key));
        Assert.True(first.Remove(key, one));
        Assert.Equal(two, first.Current.Links[key]);
        Assert.Equal(two, second.Get(key));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Replacing_a_deleted_publication_survives_a_busy_index_and_a_restart(bool anotherDelay)
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "uploads.json");
        var uploads = new ReplayUploads(path);
        var one = new ReplayUploadResult("abcDEF1234", SiteReplay, "token");
        var two = new ReplayUploadResult("ZZZ1234567", "https://site.test/replay/ZZZ1234567", "new-token");
        const string key = "games/one.hpr";
        Assert.True(uploads.Set(key, one));
        using (File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(uploads.Remove(key, one));
            Assert.Null(uploads.Get(key));
            if (anotherDelay)
            {
                Assert.False(uploads.Set(key, two));
                Assert.Equal(two, uploads.Get(key));
                Assert.False(uploads.Remove(key, two));
                Assert.Null(uploads.Get(key));
            }
        }

        Assert.True(uploads.Set(key, two));
        Assert.Equal(two, new ReplayUploads(path).Get(key));
    }

    [Fact]
    public void A_legacy_item_without_timestamp_is_identified_by_its_link_and_delete_token()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "uploads.json");
        const string key = "games/one.hpr";
        File.WriteAllText(path, """{"games/one.hpr":{"id":"abcDEF1234","url":"https://site.test/replay/abcDEF1234","deleteToken":"token"}}""");
        var uploads = new ReplayUploads(path);
        var one = Assert.IsType<ReplayUploadResult>(uploads.Get(key));
        Assert.True(uploads.Remove(key, one with { UploadedAt = DateTime.UnixEpoch }));
        Assert.Null(new ReplayUploads(path).Get(key));
    }
}

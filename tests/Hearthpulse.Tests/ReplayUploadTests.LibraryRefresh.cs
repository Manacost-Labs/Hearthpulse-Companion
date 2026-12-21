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

    [Fact]
    public async Task Changing_mode_while_waiting_for_the_first_history_read_disarms_the_old_list_immediately()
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
        library.UploadAll.Execute(null);
        Assert.True(library.ConfirmingBatch);
        try
        {
            vm.SetHistoryFilter.Execute("Ranked");
            Assert.False(library.ConfirmingBatch);
            library.UploadAll.Execute(null);
            library.ConfirmBatch.Execute(null);
            await vm.LibraryIdleAsync();
            Assert.Empty(site.Posts);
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
}

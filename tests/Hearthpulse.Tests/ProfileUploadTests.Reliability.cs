using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Data;

namespace Hearthpulse.Tests;

/// <summary>
/// How the sender answers the site's failures (docs/profile-upload.md "Answers"): 401 renews, 413 splits, 429/5xx wait
/// (with jitter, at least the site's <c>Retry-After</c>), other 4xx stop until retried, and the queue survives a crash.
/// </summary>
public sealed partial class ProfileUploadTests
{
    private static readonly TimeSpan Wait30 = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task A_401_forces_one_refresh_and_sends_the_same_batch_with_the_new_token()
    {
        var game = Saved(Ranked());
        var tokens = new FakeTokens(this) { Next = "acc-2" };
        var uploader = Uploader(tokens: tokens);
        uploader.OnGameFinished(Outcome(game));
        _site.Script.Enqueue(401);

        await uploader.PassAsync(CancellationToken.None);

        Assert.Equal(["acc-1"], tokens.Rejected);
        Assert.Equal([401, 202], _site.Requests.Select(r => r.Status));
        Assert.Equal(["Bearer acc-1", "Bearer acc-2"], _site.Requests.Select(r => r.Authorization));
        Assert.Equal(0, uploader.PendingCount);
        Assert.Equal(ProfileGameState.Sent, uploader.SyncOf(game).State);
    }

    [Fact]
    public async Task A_401_waits_for_the_refresh_under_way_and_drops_nothing()
    {
        // The provider-only uploader: every token comes from IAccessTokenProvider, as AccountService gives it.
        var games = Enumerable.Range(0, 3).Select(_ => Saved(Ranked())).ToList();
        var tokens = new FakeTokens(this) { Next = "acc-2", Hold = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously) };
        var uploader = new ProfileUploader(new ProfileUploadClient(new HttpClient(_site), new Uri("https://site.test/api/v1/")), tokens,
            () => Session, () => _enabled, _history, new ProfileUploadQueue(QueuePath))
        {
            UtcNow = () => _now,
            Jitter = () => 0,
        };
        games.ForEach(g => uploader.OnGameFinished(Outcome(g)));
        _site.Script.Enqueue(401);

        var pass = uploader.PassAsync(CancellationToken.None);
        await tokens.Refreshing.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // The refresh runs: nothing else goes out and every game still waits.
        Assert.Single(_site.Requests);
        Assert.Equal(3, uploader.PendingCount);
        tokens.Hold.SetResult(true);
        await pass.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal([401, 202], _site.Requests.Select(r => r.Status));
        Assert.Equal("Bearer acc-2", _site.Requests[^1].Authorization);
        Assert.Equal(3, _site.Requests[^1].Events.Count);
        Assert.Equal(0, uploader.PendingCount);
        Assert.Equal(1, tokens.Refreshes);
    }

    [Fact]
    public async Task A_401_that_persists_pauses_without_dropping_and_refreshes_at_most_every_five_minutes()
    {
        var game = Saved(Ranked());
        var tokens = new FakeTokens(this) { Next = "acc-1" };
        var uploader = Uploader(tokens: tokens);
        uploader.OnGameFinished(Outcome(game));
        _site.Status = 401;

        Assert.Equal(Wait30, await uploader.PassAsync(CancellationToken.None));
        Assert.Equal((1, 2, 1), (tokens.Refreshes, _site.Requests.Count, uploader.PendingCount));
        _now += Wait30;
        Assert.Equal(TimeSpan.FromSeconds(60), await uploader.PassAsync(CancellationToken.None));
        Assert.Equal((1, 3, 1), (tokens.Refreshes, _site.Requests.Count, uploader.PendingCount)); // no second refresh within 5 min
        Assert.Equal(ProfileGameState.Paused, uploader.SyncOf(game).State);

        _now += TimeSpan.FromMinutes(5);
        _site.Status = 202;
        await uploader.PassAsync(CancellationToken.None);
        Assert.Equal(0, uploader.PendingCount);
        Assert.Equal(ProfileGameState.Sent, uploader.SyncOf(game).State);
    }

    [Fact]
    public async Task A_refresh_that_ends_the_sign_in_keeps_the_games_queued()
    {
        var game = Saved(Ranked());
        var tokens = new FakeTokens(this) { Next = null };
        var uploader = Uploader(tokens: tokens);
        uploader.OnGameFinished(Outcome(game));
        _site.Script.Enqueue(401);

        Assert.Equal(Wait30, await uploader.PassAsync(CancellationToken.None));
        Assert.Single(_site.Requests);
        Assert.Equal(1, uploader.PendingCount);
    }

    [Fact]
    public async Task A_413_splits_the_batch_parks_the_event_too_large_alone_and_retry_sends_it_again()
    {
        var games = Enumerable.Range(0, 3).Select(_ => Saved(Ranked())).ToList();
        var uploader = Uploader();
        games.ForEach(g => uploader.OnGameFinished(Outcome(g)));
        _site.TooLargeEvent = ProfileEvents.GameEventId(games[1]);

        await uploader.PassAsync(CancellationToken.None);

        // [a b c] → 413; [a] → 202; [b c] → 413; [b] → 413, parked; [c] → 202.
        Assert.Equal([413, 202, 413, 413, 202], _site.Requests.Select(r => r.Status));
        Assert.Equal(0, uploader.PendingCount);
        Assert.Equal(1, uploader.ParkedCount);
        Assert.Equal(new ProfileGameSync(ProfileGameState.Parked, "TOO_LARGE"), uploader.SyncOf(games[1]));
        Assert.Equal(ProfileGameState.Sent, uploader.SyncOf(games[0]).State);
        Assert.Equal(ProfileGameState.Sent, uploader.SyncOf(games[2]).State);
        Assert.True(uploader.CanRetry);
        // Parked survives a restart.
        Assert.Equal(1, Uploader().ParkedCount);

        _site.TooLargeEvent = null;
        uploader.RetryNow();
        await uploader.PassAsync(CancellationToken.None);
        Assert.Equal(0, uploader.ParkedCount);
        Assert.Equal(ProfileGameState.Sent, uploader.SyncOf(games[1]).State);
        Assert.False(uploader.CanRetry);
    }

    [Fact]
    public async Task A_429_waits_for_the_sites_Retry_After_even_when_kicked_or_retried()
    {
        var game = Saved(Ranked());
        var uploader = Uploader();
        uploader.OnGameFinished(Outcome(game));
        _site.Status = 429;
        _site.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(10));

        Assert.Equal(TimeSpan.FromMinutes(10), await uploader.PassAsync(CancellationToken.None));
        uploader.Kick();
        Assert.Equal(TimeSpan.FromMinutes(10), await uploader.PassAsync(CancellationToken.None));
        uploader.RetryNow();
        _now += TimeSpan.FromMinutes(4);
        Assert.Equal(TimeSpan.FromMinutes(6), await uploader.PassAsync(CancellationToken.None));
        Assert.Single(_site.Requests);
        Assert.Equal(_now + TimeSpan.FromMinutes(6), uploader.RetryAt);

        _now += TimeSpan.FromMinutes(6);
        _site.Status = 202;
        await uploader.PassAsync(CancellationToken.None);
        Assert.Equal(0, uploader.PendingCount);
        Assert.Null(uploader.RetryAt);
    }

    [Fact]
    public async Task A_5xx_Retry_After_is_capped_and_a_short_one_does_not_shorten_the_backoff()
    {
        var game = Saved(Ranked());
        var uploader = Uploader();
        uploader.OnGameFinished(Outcome(game));
        _site.Status = 503;
        _site.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromDays(2));

        Assert.Equal(ProfileUploader.MaxRetryAfter, await uploader.PassAsync(CancellationToken.None));
        _now += ProfileUploader.MaxRetryAfter;
        _site.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
        Assert.Equal(TimeSpan.FromSeconds(60), await uploader.PassAsync(CancellationToken.None));
        Assert.Equal(1, uploader.PendingCount);
    }

    [Fact]
    public async Task The_backoff_is_up_to_a_fifth_longer_at_random()
    {
        var game = Saved(Ranked());
        var uploader = Uploader(jitter: () => 1);
        uploader.OnGameFinished(Outcome(game));
        _site.Offline = true;

        Assert.Equal(TimeSpan.FromSeconds(36), await uploader.PassAsync(CancellationToken.None));
        _now += TimeSpan.FromSeconds(36);
        Assert.Equal(TimeSpan.FromSeconds(72), await uploader.PassAsync(CancellationToken.None));
    }

    [Fact]
    public async Task A_403_stops_sending_until_retried_and_keeps_every_game()
    {
        var first = Saved(Ranked());
        var second = Saved(Ranked());
        var uploader = Uploader();
        uploader.OnGameFinished(Outcome(first));
        _site.Status = 403;

        await uploader.PassAsync(CancellationToken.None);
        Assert.Equal("FORBIDDEN", uploader.Halted);
        Assert.True(uploader.CanRetry);
        Assert.Contains("Sending is stopped until you retry.", uploader.Status, StringComparison.Ordinal);

        // Stopped: a new game waits too, nothing is sent even much later.
        uploader.OnGameFinished(Outcome(second));
        _now += TimeSpan.FromHours(2);
        await uploader.PassAsync(CancellationToken.None);
        Assert.Single(_site.Requests);
        Assert.Equal(2, uploader.PendingCount);
        Assert.Equal(new ProfileGameSync(ProfileGameState.Paused, "FORBIDDEN"), uploader.SyncOf(second));

        _site.Status = 202;
        uploader.RetryNow();
        await uploader.PassAsync(CancellationToken.None);
        Assert.Null(uploader.Halted);
        Assert.Equal(0, uploader.PendingCount);
        Assert.Equal(ProfileGameState.Sent, uploader.SyncOf(second).State);
    }

    [Fact]
    public void A_full_queue_counts_what_it_dropped_until_the_player_saw_it()
    {
        var queue = new ProfileUploadQueue(QueuePath);
        queue.Adopt("u-1");
        queue.Enqueue(Enumerable.Range(0, ProfileUploadQueue.MaxPending + 7)
            .Select(i => new ProfileEvent(ProfileEvents.EventId("d" + i), ProfileEvents.Constructed, "2026-10-22T10:00:00Z", new JsonObject())), _now);
        Assert.Equal(7, queue.DroppedCount);
        queue.Flush();
        Assert.Equal(7, new ProfileUploadQueue(QueuePath).DroppedCount);
        Assert.Contains("queue full, 7 oldest games dropped", TestDataFolder.ReadLog(), StringComparison.Ordinal);

        queue.ForgetDropped();
        queue.Flush();
        Assert.Equal(0, new ProfileUploadQueue(QueuePath).DroppedCount);
    }

    [Fact]
    public void A_crash_mid_write_leaves_a_readable_queue()
    {
        var queue = new ProfileUploadQueue(QueuePath);
        queue.Adopt("u-1");
        var done = new ProfileEvent(ProfileEvents.EventId("c1"), ProfileEvents.Constructed, "2026-10-22T10:00:00Z", new JsonObject());
        var open = new ProfileEvent(ProfileEvents.EventId("c2"), ProfileEvents.Constructed, "2026-10-22T10:00:00Z", new JsonObject());
        queue.Enqueue([done, open], _now);
        queue.Flush();

        // The settled id was appended, then the app died before the queue was written; a temp file and a torn line remain.
        File.AppendAllText(QueuePath + ".settled", done.EventId + "\n" + "3f2a-torn");
        var temp = QueuePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, "{\"half");

        var restarted = new ProfileUploadQueue(QueuePath);
        Assert.Equal(1, restarted.PendingCount);
        Assert.Equal(ProfileSyncState.Sent, restarted.StateOf(done.EventId).State);
        Assert.Equal(ProfileSyncState.Queued, restarted.StateOf(open.EventId).State);
        Assert.False(File.Exists(temp));

        // An unreadable queue file is kept aside, not overwritten.
        File.WriteAllText(QueuePath, "{ not json");
        var fresh = new ProfileUploadQueue(QueuePath);
        Assert.Equal(0, fresh.PendingCount);
        Assert.True(File.Exists(QueuePath + ".corrupt"));
    }

    [Fact]
    public async Task Each_game_says_where_it_stands_with_the_profile_after_a_restart_too()
    {
        var sent = Saved(Ranked());
        var refused = Saved(Ranked("Loss"));
        var warned = Saved(Ranked());
        var notYet = Saved(Ranked());
        var imported = Saved(Ranked() with { Source = Hearthpulse.Core.Migration.HdtImport.Source });
        var uploader = Uploader();
        _site.Reject[ProfileEvents.GameEventId(refused)] = ("INVALID_EVENT", "result");
        _site.Warn[ProfileEvents.GameEventId(warned)] = "rankBefore.starLevel";
        foreach (var g in new[] { sent, refused, warned })
        {
            uploader.OnGameFinished(Outcome(g));
        }

        Assert.Equal(ProfileGameState.Queued, uploader.SyncOf(sent).State);
        await uploader.PassAsync(CancellationToken.None);

        foreach (var u in new[] { uploader, Uploader() })
        {
            Assert.Equal(new ProfileGameSync(ProfileGameState.Sent, null), u.SyncOf(sent));
            Assert.Equal(new ProfileGameSync(ProfileGameState.Refused, "INVALID_EVENT"), u.SyncOf(refused));
            Assert.Equal(new ProfileGameSync(ProfileGameState.SentWithoutStatistics, "INVALID_STATISTICS"), u.SyncOf(warned));
            Assert.Equal(new ProfileGameSync(ProfileGameState.NotYet, null), u.SyncOf(notYet));
            Assert.Equal(new ProfileGameSync(ProfileGameState.Skipped, "IMPORTED"), u.SyncOf(imported));
        }

        _enabled = false;
        Assert.Equal(ProfileGameState.Off, uploader.SyncOf(notYet).State);
        _enabled = true;
        _user = null;
        Assert.Equal(ProfileGameState.SignedOut, uploader.SyncOf(notYet).State);
    }

    [Fact]
    public void Games_the_profile_does_not_keep_say_why()
    {
        var game = Ranked();
        Assert.Null(ProfileEvents.SkipReason(game));
        Assert.Equal("IMPORTED", ProfileEvents.SkipReason(game with { Source = Hearthpulse.Core.Migration.FirestoneImport.Source }));
        Assert.Equal("ABANDONED", ProfileEvents.SkipReason(game with { Result = GameRecord.AbandonedResult }));
        Assert.Equal("DATE", ProfileEvents.SkipReason(game with { StartedAt = new DateTime(2010, 1, 1, 0, 0, 0, DateTimeKind.Utc) }));
        Assert.Equal("FORMAT", ProfileEvents.SkipReason(game with { Format = "FT_TWIST" }));
        Assert.Equal("RESULT", ProfileEvents.SkipReason(game with { Result = "?" }));
        Assert.Equal("CLASS", ProfileEvents.SkipReason(game with { OpponentClass = "NEUTRAL" }));
        Assert.Equal("MODE", ProfileEvents.SkipReason(game with { Mode = "Tavern Brawl" }));
    }

    [Fact]
    public void A_game_saved_with_its_rank_text_only_goes_with_rankBefore()
    {
        var gold = ProfileEvents.ForGame(Ranked() with { Rank = "Gold 5" })!;
        Assert.Equal(26, (int)gold.Payload["rankBefore"]!["starLevel"]!);
        Assert.False(gold.Payload["rankBefore"]!.AsObject().ContainsKey("legendRank"));

        var legend = ProfileEvents.ForGame(Ranked() with { RankLegend = 1204 })!;
        Assert.Equal((51, 1204), ((int)legend.Payload["rankBefore"]!["starLevel"]!, (int)legend.Payload["rankBefore"]!["legendRank"]!));
    }

    [Theory]
    [InlineData("{}", true)] // a file without the switch: on, the default
    [InlineData("{\"UploadGamesToProfile\": true}", true)] // sending before the opt-in beta: stays on
    [InlineData("{\"UploadGamesToProfile\": false}", false)] // turned off in Settings before it (on was the default): stays off
    [InlineData("{\"UploadGamesToProfile\": false, \"ProfileUploadConsentVersion\": 1}", true)] // the beta's card never answered
    [InlineData("{\"UploadGamesToProfile\": false, \"ProfileUploadConsentVersion\": 1, \"ProfileUploadAsked\": true}", true)] // "Not now"
    [InlineData("{\"UploadGamesToProfile\": true, \"ProfileUploadConsentVersion\": 1, \"ProfileUploadAsked\": true}", true)] // "Send games"
    public void The_migration_turns_sending_on_unless_the_player_switched_it_off(string file, bool expectedOn)
    {
        // A saved sign-in beside the file changes nothing: everyone signed in sends unless they turned it off.
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, file);
        File.WriteAllText(Path.Combine(_dir, "account.dat"), "x");

        var settings = AppSettings.Load(path);
        Assert.Equal((expectedOn, 2), (settings.UploadGamesToProfile, settings.ProfileUploadConsentVersion));
        Assert.DoesNotContain("ProfileUploadAsked", settings.ToJson(), StringComparison.Ordinal);

        // Once: a later load keeps what the player chose meanwhile, off included.
        settings.UploadGamesToProfile = false;
        File.WriteAllText(path, settings.ToJson());
        Assert.False(AppSettings.Load(path).UploadGamesToProfile);
    }

    [Fact]
    public void A_new_install_sends_by_default()
    {
        var settings = AppSettings.Load(Path.Combine(_dir, "none", "settings.json"));
        Assert.Equal((true, 2), (settings.UploadGamesToProfile, settings.ProfileUploadConsentVersion));
    }

    /// <summary>The account's token provider: the test's current token, and a refresh that can be held open.</summary>
    private sealed class FakeTokens(ProfileUploadTests test) : IAccessTokenProvider
    {
        public string? Next { get; init; }

        public TaskCompletionSource<bool>? Hold { get; init; }

        public TaskCompletionSource<bool> Refreshing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<string?> Rejected { get; } = [];

        public int Refreshes => Rejected.Count;

        public Task<string?> GetValidAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(test._token);

        public async Task<string?> ForceRefreshAsync(string? rejected, CancellationToken cancellationToken = default)
        {
            Rejected.Add(rejected);
            Refreshing.TrySetResult(true);
            if (Hold is not null)
            {
                await Hold.Task.WaitAsync(cancellationToken);
            }

            test._token = Next;
            return Next;
        }
    }
}

using System.Net;
using System.Text;
using System.Text.Json;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// Sign-in that holds up (docs/accounts-api.md): single-flight refresh, the new pair on disk before its access token is
/// used, a refresh lost on the wire, invalid_grant as "session ended", the server's verification page, the code's
/// countdown and expiry, revoke on sign-out (also offline) and the three-day renewal banner. A fake site, no network.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed partial class AccountAuthTests : IDisposable
{
    private const string Site = "https://site.test";
    private readonly string _dir = TestDataFolder.Scratch("account-auth");
    private readonly AuthSite _site = new();
    private readonly TokenStore _store;
    private readonly List<Uri> _opened = [];
    private DateTime _now = new(2026, 10, 23, 12, 0, 0, DateTimeKind.Utc);

    public AccountAuthTests()
    {
        Directory.CreateDirectory(_dir);
        _store = new TokenStore(Path.Combine(_dir, "account.dat"));
        _site.Store = _store;
        LocBindingTests.Headless.Run(() => Loc.Instance.SetLanguage(Loc.English));
    }

    public void Dispose() => TestDataFolder.TryDelete(_dir);

    private AccountService Service(Func<TimeSpan, CancellationToken, Task>? delay = null) =>
        new(new AccountClient(new HttpClient(_site), AuthSite.Base), _store, url => { _opened.Add(url); return true; }, new AccountActivity(null))
        {
            Delay = delay ?? ((wait, token) =>
            {
                _now += wait;
                token.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            }),
            UtcNow = () => _now,
        };

    /// <summary>Signed in with an access token that is already due (the site issues 1-second tokens until told otherwise).</summary>
    private async Task<AccountService> SignedInAsync(int accessSeconds = 1)
    {
        _site.ExpiresIn = accessSeconds;
        var account = Service();
        Assert.Null(await account.SignInAsync((_, _) => { }));
        _site.ExpiresIn = 900;
        return account;
    }

    // --- 1. Single-flight refresh ------------------------------------------------------------------------------------

    [Fact]
    public async Task Concurrent_callers_share_exactly_one_refresh()
    {
        var account = await SignedInAsync();
        _site.RefreshHold = new TaskCompletionSource();

        // Uploaders, API calls and a 401 retry all at once while the token is due.
        var calls = Enumerable.Range(0, 8).Select(_ => account.GetValidAccessTokenAsync())
            .Concat(Enumerable.Range(0, 3).Select(_ => account.GetAccessTokenAsync()))
            .Concat(Enumerable.Range(0, 3).Select(_ => account.ForceRefreshAsync("acc-1")))
            .ToList();
        await _site.RefreshReached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.All(calls, c => Assert.False(c.IsCompleted));
        _site.RefreshHold.SetResult();

        var tokens = await Task.WhenAll(calls);
        Assert.All(tokens, t => Assert.Equal("acc-2", t));
        Assert.Equal(1, _site.RefreshCalls);
    }

    [Fact]
    public async Task A_caller_with_a_valid_token_waits_for_the_refresh_under_way()
    {
        // The token still has 15 minutes, but "Check now" rotates the pair: the site revokes acc-1 at once.
        var account = await SignedInAsync(accessSeconds: 900);
        _site.RefreshHold = new TaskCompletionSource();
        var check = account.CheckNowAsync();
        await _site.RefreshReached.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var token = account.GetValidAccessTokenAsync();
        await Task.Delay(50);
        Assert.False(token.IsCompleted);
        _site.RefreshHold.SetResult();

        Assert.Equal("acc-2", await token);
        Assert.Null(await check);
        Assert.Equal(1, _site.RefreshCalls);
    }

    [Fact]
    public async Task A_401_forces_one_shared_refresh_and_the_call_is_sent_again_once()
    {
        // The token looks valid locally but the site revoked it (another device rotated the family, a server restart).
        var account = await SignedInAsync(accessSeconds: 900);
        _site.RevokeAccess("acc-1");

        var claims = await Task.WhenAll(account.ClaimUsageAsync("pool", "g-1"), account.ClaimUsageAsync("pool", "g-2"));

        Assert.All(claims, c => Assert.NotNull(c));
        Assert.Equal(1, _site.RefreshCalls);
        // Each call was rejected at most once with acc-1 and went through with acc-2.
        var sent = _site.ClaimTokens;
        Assert.Equal("acc-1", sent[0]);
        Assert.Equal(2, sent.Count(t => t == "acc-2"));
        Assert.InRange(sent.Count(t => t == "acc-1"), 1, 2);
        // A token that is no longer the rejected one is handed out without another refresh.
        Assert.Equal("acc-2", await account.ForceRefreshAsync("acc-1"));
        Assert.Equal(1, _site.RefreshCalls);
    }

    // --- 2. Persistence ordering ------------------------------------------------------------------------------------

    [Fact]
    public async Task The_new_refresh_token_is_on_disk_before_its_access_token_is_used()
    {
        var account = await SignedInAsync();
        _site.Log.Clear();

        await account.CheckNowAsync();
        Assert.NotNull(await account.ClaimUsageAsync("pool", "g-1"));

        // Every request that carried acc-2 found ref-2 already saved.
        var used = _site.Log.Where(r => r.Bearer == "acc-2").ToList();
        Assert.Contains(used, r => r.Path == "me");
        Assert.Contains(used, r => r.Path == "usage/claim");
        Assert.All(used, r => Assert.Equal("ref-2", r.StoredRefresh));
    }

    // --- 3. invalid_grant, network failures ---------------------------------------------------------------------------

    [Fact]
    public async Task Invalid_grant_from_any_caller_signs_out_and_says_the_session_ended()
    {
        var account = await SignedInAsync();
        var changes = 0;
        account.Changed += () => changes++;
        _site.RejectRefresh = true;

        // An uploader asks: no token, and the session is gone everywhere, with the reason kept for the card.
        Assert.Null(await account.GetValidAccessTokenAsync());

        Assert.False(account.SignedIn);
        Assert.Null(_store.Load(Site));
        Assert.Equal("INVALID_GRANT", account.LastCheckError?.Code);
        Assert.True(changes > 0);
        var state = AccountConnection.Of(account, DateTime.UtcNow);
        Assert.Equal(AccountLink.SessionEnded, state.Link);
        Assert.Equal("Сессия завершена — войдите снова", Loc.Table(Loc.Russian)["Account.Link.SessionEnded"]);
        Assert.Equal("Сессия завершена — войдите снова.", Loc.Table(Loc.Russian)["Core.Account.Error.SignInEnded"]);
        // Signing out on purpose clears it.
        await account.SignOutAsync();
        Assert.Null(account.LastCheckError);
    }

    [Fact]
    public async Task After_a_refresh_lost_on_the_wire_the_saved_token_is_read_again_and_the_retry_backs_off()
    {
        var account = await SignedInAsync();
        // The site rotates ref-1 and the answer never arrives.
        _site.DropRefreshAnswer = true;
        Assert.Null(await account.GetValidAccessTokenAsync());
        Assert.True(account.SignedIn);
        Assert.Equal(1, _site.RefreshCalls);
        _site.DropRefreshAnswer = false;

        // Right after, uploaders do not hammer the site with the same token: the backoff answers for it.
        Assert.Null(await account.GetValidAccessTokenAsync());
        Assert.Equal(1, _site.RefreshCalls);

        // Meanwhile another instance of the app got the rotated pair and saved it.
        Assert.True(_store.Save("ref-2", new AccountUser("u-42", "Anna", Entitlements.None), account.SessionExpires, Site));
        _now += TimeSpan.FromSeconds(6);

        Assert.Equal("acc-3", await account.GetValidAccessTokenAsync());
        Assert.Equal(new[] { "ref-1", "ref-2" }, _site.RefreshTokensPresented);
        Assert.Equal("ref-3", _store.Load(Site)!.Value.RefreshToken);
        Assert.True(account.SignedIn);
    }

    [Theory]
    [InlineData("u-other")]
    [InlineData("")]
    public async Task A_newer_session_of_another_or_unresolved_account_cannot_lend_its_token(string userId)
    {
        var account = await SignedInAsync();
        var prior = Assert.IsType<AccountSession>(account.Session);
        _site.DropRefreshAnswer = true;
        Assert.Null(await account.GetValidAccessTokenAsync());
        _site.DropRefreshAnswer = false;
        Assert.True(_store.Save("ref-2", new AccountUser(userId, "Bob", Entitlements.None), account.SessionExpires, Site));
        _now += TimeSpan.FromSeconds(6);

        Assert.Null(await account.GetAccessTokenForSessionAsync(prior));
        Assert.False(account.SignedIn);
        Assert.Null(account.Session);
        Assert.Equal("ref-2", _store.Load(Site)!.Value.RefreshToken);
        Assert.Equal(userId, _store.Load(Site)!.Value.User.Id);
        Assert.Equal(new[] { "ref-1" }, _site.RefreshTokensPresented);
        var upload = await account.UploadReplayForSessionAsync("data", null, prior, null, CancellationToken.None);
        Assert.Equal("SIGNED_OUT", upload.Error);
    }

    [Theory]
    [InlineData("u-other", false)]
    [InlineData("u-other", true)]
    [InlineData("", false)]
    [InlineData("", true)]
    [InlineData("u-42", false)]
    [InlineData("u-42", true)]
    public async Task The_reply_to_a_refresh_cannot_overwrite_or_remove_a_session_saved_during_the_request(string userId, bool rejected)
    {
        var account = await SignedInAsync();
        var prior = Assert.IsType<AccountSession>(account.Session);
        _site.DropRefreshAnswer = true;
        Assert.Null(await account.GetValidAccessTokenAsync());
        _site.DropRefreshAnswer = false;
        Assert.True(_store.Save("ref-2", new AccountUser("u-42", "Anna", Entitlements.None), account.SessionExpires, Site));
        _now += TimeSpan.FromSeconds(6);

        _site.RejectRefresh = rejected;
        _site.RefreshHold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refresh = account.GetAccessTokenForSessionAsync(prior);
        await _site.RefreshReached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var other = new TokenStore(Path.Combine(_dir, "account.dat"));
        try
        {
            Assert.True(other.Save("ref-later", new AccountUser(userId, "Bob", Entitlements.None), account.SessionExpires, Site));
        }
        finally
        {
            _site.RefreshHold.SetResult();
        }

        Assert.Null(await refresh);
        Assert.False(account.SignedIn);
        Assert.Equal("ref-later", other.Load(Site)?.RefreshToken);
        Assert.Equal(userId, other.Load(Site)?.User.Id);
        await account.SignOutAsync();
        Assert.Equal("ref-later", other.Load(Site)?.RefreshToken);
    }

    [Fact]
    public async Task Signing_out_in_an_older_instance_leaves_another_instances_new_sign_in_intact()
    {
        var account = await SignedInAsync();
        var other = new TokenStore(Path.Combine(_dir, "account.dat"));
        Assert.True(other.Save("ref-another", new AccountUser("u-7", "Alice", Entitlements.None), account.SessionExpires, Site));
        await account.SignOutAsync();
        Assert.Null(account.Session);
        Assert.Equal("ref-another", other.Load(Site)?.RefreshToken);
    }

    [Fact]
    public async Task An_offline_refresh_keeps_the_sign_in_and_reports_the_outage_to_replay_uploads()
    {
        var account = await SignedInAsync();
        var session = Assert.IsType<AccountSession>(account.Session);
        _site.Offline = true;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var upload = await account.UploadReplayForSessionAsync("data", null, session, Guid.NewGuid(), CancellationToken.None);
            Assert.Equal("OFFLINE", upload.Error);
            Assert.Same(session, account.Session);
            Assert.True(account.SignedIn);
        }
    }

    [Fact]
    public async Task After_a_plain_outage_the_same_saved_token_is_tried_again_after_the_pause()
    {
        var account = await SignedInAsync();
        _site.Offline = true;
        Assert.Null(await account.GetValidAccessTokenAsync());
        _site.Offline = false;

        _now += TimeSpan.FromSeconds(6);
        Assert.Equal("acc-2", await account.GetValidAccessTokenAsync());
        Assert.Equal(new[] { "ref-1" }, _site.RefreshTokensPresented);
    }

    // --- 4. The verification page and the code -----------------------------------------------------------------------

    [Fact]
    public async Task The_page_comes_from_verification_uri_complete()
    {
        DeviceCode? shown = null;
        Assert.Null(await Service().SignInAsync((code, _) => shown = code));

        Assert.Equal("https://site.test/connect/?user_code=WDJB-MJHT", Assert.Single(_opened).AbsoluteUri);
        Assert.Equal("site.test/connect", shown!.DisplayUri);
        Assert.Equal(shown.VerificationUriComplete, shown.OpenUri);
    }

    [Fact]
    public async Task Without_a_complete_page_the_plain_verification_uri_opens()
    {
        _site.Complete = null;
        Assert.Null(await Service().SignInAsync((_, _) => { }));
        Assert.Equal("https://site.test/connect/", Assert.Single(_opened).AbsoluteUri);
    }

    [Fact]
    public async Task The_server_may_move_the_page_to_the_sister_site_without_an_app_change()
    {
        _site.Verification = "https://hs-manacost.ru/connect/";
        _site.Complete = "https://hs-manacost.ru/connect/?user_code=WDJB-MJHT";
        DeviceCode? shown = null;
        Assert.Null(await Service().SignInAsync((code, _) => shown = code));

        Assert.Equal("https://hs-manacost.ru/connect/?user_code=WDJB-MJHT", Assert.Single(_opened).AbsoluteUri);
        Assert.Equal("hs-manacost.ru/connect", shown!.DisplayUri);
    }

    [Fact]
    public async Task A_complete_page_on_a_foreign_host_is_dropped_for_the_plain_one()
    {
        _site.Complete = "https://evil.test/connect/?user_code=WDJB-MJHT";
        Assert.Null(await Service().SignInAsync((_, _) => { }));
        Assert.Equal("https://site.test/connect/", Assert.Single(_opened).AbsoluteUri);
    }

    [Theory]
    [InlineData(600, "10:00")]
    [InlineData(599.2, "10:00")]
    [InlineData(432, "7:12")]
    [InlineData(59.5, "1:00")]
    [InlineData(5, "0:05")]
    [InlineData(0, "0:00")]
    [InlineData(-3, "0:00")]
    public void The_countdown_reads_minutes_and_seconds(double seconds, string text) =>
        Assert.Equal(text, DeviceCode.Countdown(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public async Task The_code_counts_down_on_the_service_clock_and_runs_out()
    {
        _site.AlwaysPending = true;
        DeviceCode? shown = null;
        var start = _now;

        var error = await Service().SignInAsync((code, _) => shown = code);

        Assert.Equal(start.AddSeconds(600), shown!.ExpiresAt);
        Assert.Equal(TimeSpan.FromSeconds(600), shown.Remaining(start));
        Assert.Equal(TimeSpan.FromMinutes(7), shown.Remaining(start.AddMinutes(3)));
        Assert.False(shown.Expired(start.AddSeconds(599)));
        Assert.True(shown.Expired(start.AddSeconds(600)));
        Assert.Equal("EXPIRED_TOKEN", error!.Code);
        Assert.True(_now >= shown.ExpiresAt);
    }

    [Fact]
    public void The_card_counts_down_and_keeps_a_code_that_ran_out_with_a_new_code_button()
    {
        _site.AlwaysPending = true;
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = true;
        var account = Service((wait, token) =>
        {
            if (first)
            {
                first = false;
                return release.Task.WaitAsync(token);
            }

            _now += wait;
            return Task.CompletedTask;
        });

        LocBindingTests.Headless.Run(() =>
        {
            Loc.Instance.SetLanguage(Loc.English);
            var model = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestDataFolder.App);
            model.AttachAccount(account);
            model.SignIn.Execute(null);
            Pump(() => model.AccountHasCode);

            Assert.True(model.AccountCodeLive);
            Assert.Equal("WDJB-MJHT", model.AccountUserCode);
            Assert.Equal("The code is valid for 10:00 more", model.AccountCodeCountdown);
            _now += TimeSpan.FromSeconds(61);
            Assert.Equal("The code is valid for 8:59 more", model.AccountCodeCountdown);

            release.SetResult();
            Pump(() => !model.AccountWaiting);

            // Not silently back to the sign-in button: the code stays, greyed out, with "Get a new code".
            Assert.True(model.AccountCodeExpired);
            Assert.True(model.AccountCodePanel);
            Assert.False(model.AccountSignedOut);
            Assert.False(model.AccountCodeLive);
            Assert.Equal("WDJB-MJHT", model.AccountUserCode);
            Assert.Equal("The code has expired", model.AccountCodeCountdown);
            Assert.Equal(Loc.T("Core.Account.Error.ExpiredToken"), model.AccountMessage);

            model.CancelSignIn.Execute(null);
            Pump(() => model.AccountSignedOut);
            Assert.False(model.AccountCodeExpired);
            Assert.False(model.AccountHasCode);
        });
    }

    // --- 5. Sign-out ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Sign_out_revokes_the_refresh_token_first_then_clears_the_store()
    {
        var account = await SignedInAsync(accessSeconds: 900);

        await account.SignOutAsync();

        var revoke = Assert.Single(_site.Log, r => r.Path == "oauth/revoke");
        Assert.Equal("ref-1", revoke.Token);
        // The store still held the session when the site was asked; afterwards it is gone.
        Assert.Equal("ref-1", revoke.StoredRefresh);
        Assert.Null(_store.Load(Site));
        Assert.False(account.SignedIn);
        Assert.Null(await account.GetValidAccessTokenAsync());
    }

    [Fact]
    public async Task Sign_out_offline_still_clears_the_tokens()
    {
        var account = await SignedInAsync(accessSeconds: 900);
        _site.Offline = true;

        await account.SignOutAsync();

        Assert.False(account.SignedIn);
        Assert.Null(_store.Load(Site));
        Assert.Null(await account.GetValidAccessTokenAsync());
        Assert.Null(account.LastCheckError);
        Assert.Equal(AccountLink.SignedOut, AccountConnection.Of(account, DateTime.UtcNow).Link);
    }

    [Fact]
    public async Task Sign_out_does_not_wait_forever_for_a_site_that_never_answers_the_revoke()
    {
        var account = await SignedInAsync(accessSeconds: 900);
        _site.HangRevoke = true;

        await account.SignOutAsync().WaitAsync(TimeSpan.FromSeconds(30));

        Assert.False(account.SignedIn);
        Assert.Null(_store.Load(Site));
    }

    // --- 6. The 30 days and the renewal banner -------------------------------------------------------------------------

    [Theory]
    [InlineData(10 * 24, false)]
    [InlineData(3 * 24 + 1, false)]
    [InlineData(3 * 24 - 1, true)]
    [InlineData(12, true)]
    public async Task The_renewal_banner_shows_within_three_days_of_the_end(int hoursLeft, bool banner)
    {
        _site.Issue("ref-saved");
        Assert.True(_store.Save("ref-saved", new AccountUser("u-42", "Anna", Entitlements.None), _now.AddHours(hoursLeft), Site));
        var account = Service();
        await account.RestoreAsync();

        Assert.Equal(banner, account.SessionEndingSoon);
        Assert.Equal(TimeSpan.FromDays(3), AccountService.EndingSoonWindow);
        Assert.StartsWith(banner ? "Your sign-in ends on " : "Signed in until ", account.SessionNote, StringComparison.Ordinal);

        LocBindingTests.Headless.Run(() =>
        {
            var model = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestDataFolder.App);
            model.AttachAccount(account);
            Assert.Equal(banner, model.AccountSessionEndingSoon);
            Assert.Equal(!banner, model.AccountSessionNoteQuiet);
            Assert.Equal("AN", model.AccountAvatarInitials);
        });
    }

    [Fact]
    public async Task Renew_sign_in_starts_a_new_device_flow_and_replaces_the_session()
    {
        _site.Issue("ref-saved");
        Assert.True(_store.Save("ref-saved", new AccountUser("u-42", "Anna", Entitlements.None), _now.AddDays(2), Site));
        var account = Service();
        await account.RestoreAsync();
        Assert.True(account.SessionEndingSoon);

        Assert.Null(await account.SignInAsync((_, _) => { }));

        Assert.False(account.SessionEndingSoon);
        Assert.Equal(_now + AccountService.SessionLifetime - TimeSpan.FromMinutes(1), account.SessionExpires);
        Assert.Contains(_site.Log, r => r.Path == "oauth/revoke" && r.Token == "ref-1");
        Assert.Equal("Сессия действует до {0}", Loc.Table(Loc.Russian)["Core.Account.SignedInUntil"]);
        Assert.Equal("Продлить вход", Loc.Table(Loc.Russian)["Settings.Account.SignInAgain"]);
    }

    // --- /me -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_avatar_letters_come_from_me_and_survive_a_restart()
    {
        await SignedInAsync(accessSeconds: 900);
        Assert.Equal("AN", _store.Load(Site)!.Value.User.AvatarInitials);
        Assert.Equal("ZU", AccountUser.Initials("zu", "whatever"));
        Assert.Equal("AP", AccountUser.Initials(null, "anna pavlova"));
        Assert.Equal("AP", AccountUser.Initials("<b>", "Anna Pavlova"));
        Assert.Equal("?", AccountUser.Initials(" ", "  "));
    }

    private static void Pump(Func<bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(20);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < until, "the view model did not get there in time");
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
    }

    /// <summary>hearthpulse.net's OAuth endpoints, /me and usage/claim in miniature; every request is logged with what the store held then.</summary>
    private sealed class AuthSite : HttpMessageHandler
    {
        public const string Base = "https://site.test/api/v1/";
        private readonly HashSet<string> _refresh = [];
        private readonly HashSet<string> _access = [];
        private readonly List<string> _presented = [];
        private readonly List<string> _claimTokens = [];
        private int _issued;
        private int _refreshCalls;

        public sealed record Request(string Path, string? Token, string? Bearer, string? StoredRefresh);

        public List<Request> Log { get; } = [];

        public TokenStore? Store { get; set; }

        public string Verification { get; set; } = "https://site.test/connect/";

        public string? Complete { get; set; } = "https://site.test/connect/?user_code=WDJB-MJHT";

        public int ExpiresIn { get; set; } = 900;

        public bool AlwaysPending { get; set; }

        public bool Offline { get; set; }

        public bool RejectRefresh { get; set; }

        public bool DropRefreshAnswer { get; set; }

        public bool HangRevoke { get; set; }
        public bool BadRevokeBody { get; set; }
        public bool ProfileUnavailable { get; set; }
        public TaskCompletionSource? ProfileHold { get; set; }
        public TaskCompletionSource ProfileReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource? RefreshHold { get; set; }

        public TaskCompletionSource RefreshReached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int RefreshCalls => Volatile.Read(ref _refreshCalls);

        public string[] RefreshTokensPresented
        {
            get
            {
                lock (_presented)
                {
                    return [.. _presented];
                }
            }
        }

        public string[] ClaimTokens
        {
            get
            {
                lock (_claimTokens)
                {
                    return [.. _claimTokens];
                }
            }
        }

        public void Issue(string refreshToken) => _refresh.Add(refreshToken);

        public void RevokeAccess(string accessToken)
        {
            lock (_access)
            {
                _access.Remove(accessToken);
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Offline)
            {
                throw new HttpRequestException("offline");
            }

            var path = request.RequestUri!.AbsolutePath["/api/v1/".Length..];
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var form = body.StartsWith('{') ? [] : body.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2))
                .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => p.Length > 1 ? Uri.UnescapeDataString(p[1].Replace('+', ' ')) : string.Empty);
            var bearer = request.Headers.Authorization?.Parameter;
            lock (Log)
            {
                Log.Add(new Request(path, form.GetValueOrDefault("token") ?? form.GetValueOrDefault("refresh_token"), bearer, Store?.Load(Site)?.RefreshToken));
            }

            switch (path)
            {
                case "oauth/device/code":
                    return Json(200, new Dictionary<string, object?>
                    {
                        ["device_code"] = "dev-1", ["user_code"] = "WDJB-MJHT", ["verification_uri"] = Verification,
                        ["verification_uri_complete"] = Complete, ["expires_in"] = 600, ["interval"] = 5,
                    });
                case "oauth/token" when form.GetValueOrDefault("grant_type") == AccountClient.DeviceGrant:
                    return AlwaysPending ? Json(400, new { error = "authorization_pending" }) : Issue();
                case "oauth/token":
                    return await RefreshAsync(form.GetValueOrDefault("refresh_token") ?? string.Empty);
                case "oauth/revoke":
                    if (BadRevokeBody)
                    {
                        var gateway = new StringContent("Bad gateway");
                        gateway.Headers.ContentType!.CharSet = "unknown-gateway-encoding";
                        return new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = gateway };
                    }

                    if (HangRevoke)
                    {
                        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                    }

                    _refresh.Remove(form.GetValueOrDefault("token") ?? string.Empty);
                    return Json(200, new { });
                case "me" when Known(bearer):
                    if (ProfileHold is { } profile)
                    {
                        ProfileReached.TrySetResult();
                        await profile.Task.WaitAsync(cancellationToken);
                    }

                    if (ProfileUnavailable)
                    {
                        return Json(503, new { error = "server_error" });
                    }

                    return Json(200, new
                    {
                        user = new { id = "u-42", publicProfileId = "p", profileUrl = "https://site.test/profile/", email = "a@b.c", name = "Anna", avatarInitials = "AN" },
                        subscription = new { hasAccess = false, source = "none", stale = false, entitlements = new { arena = false } },
                    });
                case "usage/claim" when Known(bearer):
                    lock (_claimTokens)
                    {
                        _claimTokens.Add(bearer!);
                    }

                    return Json(200, new { allowed = true, unlimited = false, used = 1, limit = 3, resetsAt = "2026-10-24T00:00:00.000Z" });
                case "usage/claim":
                    lock (_claimTokens)
                    {
                        _claimTokens.Add(bearer ?? string.Empty);
                    }

                    return Json(401, new { error = new { code = "INVALID_ACCESS_TOKEN", message = "x" } });
                default:
                    return Json(401, new { error = new { code = "INVALID_ACCESS_TOKEN", message = "x" } });
            }
        }

        private bool Known(string? bearer)
        {
            lock (_access)
            {
                return bearer is not null && _access.Contains(bearer);
            }
        }

        private async Task<HttpResponseMessage> RefreshAsync(string token)
        {
            Interlocked.Increment(ref _refreshCalls);
            lock (_presented)
            {
                _presented.Add(token);
            }

            if (RefreshHold is { } hold)
            {
                RefreshReached.TrySetResult();
                await hold.Task;
            }

            if (RejectRefresh || !_refresh.Remove(token))
            {
                return Json(400, new { error = "invalid_grant" });
            }

            // Rotation revokes the old record at once, its access token included.
            lock (_access)
            {
                _access.Clear();
            }

            var answer = Issue();
            return DropRefreshAnswer ? throw new HttpRequestException("connection reset after the site rotated") : answer;
        }

        private HttpResponseMessage Issue()
        {
            var n = Interlocked.Increment(ref _issued);
            _refresh.Add($"ref-{n}");
            lock (_access)
            {
                _access.Add($"acc-{n}");
            }

            return Json(200, new { access_token = $"acc-{n}", refresh_token = $"ref-{n}", token_type = "Bearer", expires_in = ExpiresIn, scope = AccountClient.Scope });
        }

        private static HttpResponseMessage Json(int status, object value) =>
            new((HttpStatusCode)status) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };
    }
}

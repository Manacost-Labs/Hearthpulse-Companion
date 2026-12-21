using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Main;
using Hearthpulse.Core.Accounts;

namespace Hearthpulse.Tests;

public sealed partial class AccountAuthTests
{
    [Theory]
    [InlineData("account.dat.lock")]
    [InlineData("account.dat")]
    public async Task Offline_sign_out_prevents_restoring_the_same_session_if_the_file_is_busy(string file)
    {
        var account = await SignedInAsync(900);
        _site.Offline = true;
        var path = Path.Combine(_dir, "account.dat");
        using (File.Open(Path.Combine(_dir, file), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal("SIGN_OUT_DEFERRED", (await account.SignOutAsync())?.Code);
            Assert.False(account.SignedIn);
            var marker = await File.ReadAllBytesAsync(path + ".signed-out");
            Assert.Equal(32, marker.Length);
            Assert.DoesNotContain("ref-1", System.Text.Encoding.UTF8.GetString(marker), StringComparison.Ordinal);
        }

        Assert.Null(new TokenStore(path).Load(Site));
        Assert.False(File.Exists(path));
        Assert.False(File.Exists(path + ".signed-out"));
        var restarted = Service();
        await restarted.RestoreAsync();
        Assert.False(restarted.SignedIn);
    }

    [Fact]
    public async Task A_deferred_sign_out_cannot_clear_a_different_session()
    {
        var account = await SignedInAsync(900);
        var other = new TokenStore(Path.Combine(_dir, "account.dat"));
        Assert.True(other.Save("ref-another", new AccountUser("u-7", "Alice", Entitlements.None), account.SessionExpires, Site));
        _site.Offline = true;
        using (File.Open(Path.Combine(_dir, "account.dat.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            await account.SignOutAsync();
        }

        Assert.Equal("ref-another", other.Load(Site)?.RefreshToken);
        Assert.Equal("u-7", other.Load(Site)?.User.Id);
    }

    [Fact]
    public async Task Another_offline_instance_cannot_overwrite_the_intent_to_clear_the_current_session()
    {
        var account = await SignedInAsync(900);
        var path = Path.Combine(_dir, "account.dat");
        var other = new TokenStore(path);
        _site.Offline = true;
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal("SIGN_OUT_DEFERRED", (await account.SignOutAsync())?.Code);
            Assert.Equal(TokenStore.Removal.Deferred, other.DeleteIfCurrent("ref-other", Site));
        }

        Assert.Null(other.Load(Site));
        Assert.False(File.Exists(path));
        Assert.False(File.Exists(path + ".signed-out"));
    }

    [Fact]
    public async Task A_busy_file_during_rotation_preserves_the_new_token_in_memory_and_recovers_on_the_next_refresh()
    {
        var account = await SignedInAsync();
        var session = Assert.IsType<AccountSession>(account.Session);
        _site.RefreshHold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refresh = account.GetAccessTokenForSessionAsync(session);
        await _site.RefreshReached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using (File.Open(Path.Combine(_dir, "account.dat"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            _site.RefreshHold.SetResult();
            Assert.Equal("acc-2", await refresh);
            Assert.Equal(session, account.Session);
            Assert.Null(account.LastCheckError);
        }

        Assert.Equal("acc-3", await account.ForceRefreshAsync("acc-2"));
        Assert.Equal("ref-3", _store.Load(Site)?.RefreshToken);
        Assert.Equal(session, account.Session);
    }

    [Fact]
    public async Task A_sign_out_that_cannot_delete_or_record_its_intent_warns_and_can_be_retried()
    {
        var account = await SignedInAsync(900);
        _site.Offline = true;
        var path = Path.Combine(_dir, "account.dat");
        Directory.CreateDirectory(path + ".signed-out");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var warning = await account.SignOutAsync();
            Assert.Equal("SIGN_OUT_FAILED", warning?.Code);
            Assert.Equal(account.LastCheckError, warning);
            Assert.False(account.SignedIn);
        }

        Directory.Delete(path + ".signed-out");
        Assert.Null(await account.RetrySignOutAsync());
        Assert.Null(account.LastCheckError);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task An_unsupported_gateway_charset_cannot_prevent_local_sign_out()
    {
        var account = await SignedInAsync(900);
        _site.BadRevokeBody = true;
        await account.SignOutAsync();
        Assert.Null(_store.Load(Site));
        Assert.False(account.SignedIn);
    }

    [Fact]
    public async Task Cancelled_sign_in_brings_back_the_warning_and_the_local_retry_button()
    {
        bool hold = false;
        var account = Service((_, token) => hold ? Task.Delay(Timeout.InfiniteTimeSpan, token) : Task.CompletedTask);
        Assert.Null(await account.SignInAsync((_, _) => { }));
        var path = Path.Combine(_dir, "account.dat");
        _site.Offline = true;
        Directory.CreateDirectory(path + ".signed-out");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal("SIGN_OUT_FAILED", (await account.SignOutAsync())?.Code);
        }

        _site.Offline = false;
        hold = true;
        LocBindingTests.Headless.Run(() =>
        {
            var model = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestDataFolder.App);
            model.AttachAccount(account);
            var visible = model.CanRetryAccountCleanup;
            model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(model.CanRetryAccountCleanup))
                {
                    visible = model.CanRetryAccountCleanup;
                }
            };
            Assert.True(visible);
            model.SignIn.Execute(null);
            Pump(() => model.AccountHasCode);
            var hiddenWhileWaiting = !visible;
            model.CancelSignIn.Execute(null);
            Pump(() => model.AccountSignedOut);
            Assert.True(hiddenWhileWaiting);
            Assert.True(visible);
            Assert.Equal(Loc.T("Core.Account.Error.SignOutFailed"), model.AccountMessage);
            Directory.Delete(path + ".signed-out");
            model.RetrySignOut.Execute(null);
            Pump(() => !visible && model.AccountMessage == Loc.T("Main.Account.SignedOut"));
            Assert.False(File.Exists(path));
        });
    }

    [Fact]
    public async Task A_local_retry_waiting_for_a_new_sign_in_cannot_revoke_the_incoming_session()
    {
        var account = await SignedInAsync(900);
        var path = Path.Combine(_dir, "account.dat");
        _site.Offline = true;
        Directory.CreateDirectory(path + ".signed-out");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal("SIGN_OUT_FAILED", (await account.SignOutAsync())?.Code);
        }

        Directory.Delete(path + ".signed-out");
        _site.Offline = false;
        _site.ProfileHold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var login = account.SignInAsync((_, _) => { });
        await _site.ProfileReached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var retry = account.RetrySignOutAsync();
        _site.ProfileHold.SetResult();

        Assert.Null(await login);
        Assert.Null(await retry);
        Assert.True(account.SignedIn);
        Assert.Equal("ref-2", _store.Load(Site)?.RefreshToken);
        Assert.DoesNotContain(_site.Log, r => r.Path == "oauth/revoke" && r.Token == "ref-2");
    }

    [Fact]
    public async Task A_failed_new_profile_read_removes_the_old_sign_out_warning_if_cleanup_succeeded()
    {
        var account = await SignedInAsync(900);
        var path = Path.Combine(_dir, "account.dat");
        _site.Offline = true;
        Directory.CreateDirectory(path + ".signed-out");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal("SIGN_OUT_FAILED", (await account.SignOutAsync())?.Code);
        }

        Directory.Delete(path + ".signed-out");
        _site.Offline = false;
        _site.ProfileUnavailable = true;
        LocBindingTests.Headless.Run(() =>
        {
            var model = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestDataFolder.App);
            model.AttachAccount(account);
            Assert.True(model.CanRetryAccountCleanup);
            model.SignIn.Execute(null);
            Pump(() => !model.AccountWaiting);
            Assert.False(File.Exists(path));
            Assert.Equal(Loc.T("Core.Account.Error.ServerError"), model.AccountMessage);
            Assert.False(model.CanRetryAccountCleanup);
            Assert.Null(account.LastCheckError);
        });
    }

    [Fact]
    public async Task A_failed_profile_read_that_leaves_a_pending_session_on_disk_offers_cleanup()
    {
        var account = Service((_, _) => Task.CompletedTask);
        _site.ProfileUnavailable = true;
        _site.ProfileHold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pending = account.SignInAsync((_, _) => { });
        await _site.ProfileReached.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var path = Path.Combine(_dir, "account.dat");
        Directory.CreateDirectory(path + ".signed-out");
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            _site.ProfileHold.SetResult();
            Assert.Equal("SERVER_ERROR", (await pending)?.Code);
            Assert.Equal("SIGN_OUT_FAILED", account.LastCheckError?.Code);
        }

        Directory.Delete(path + ".signed-out");
        Assert.Null(await account.RetrySignOutAsync());
        Assert.False(File.Exists(path));
        Assert.Null(account.LastCheckError);
    }
}

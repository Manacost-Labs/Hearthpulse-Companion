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
        Assert.Null(await account.SignOutAsync());
        Assert.Null(account.LastCheckError);
        Assert.False(File.Exists(path));
    }
}

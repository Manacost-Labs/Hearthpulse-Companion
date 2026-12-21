using System.Net;
using System.Text;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Updates;

namespace Hearthpulse.Tests;

/// <summary>
/// The fallback feed in the check and the loop: when the GitHub API cannot be asked (no network to it, its rate limit,
/// a server error) the signed latest.json of the newest release answers instead, and its files are fetched by tag. The
/// API stays the source while it answers, and the fallback fails closed: no keys, no signature, a signature by another
/// key or a changed byte leave the API's failure as the answer. Also the Authenticode rule, the download progress, the
/// saved moment of the last check and the immediate retry after a failed round. No network: a fake server answers.
/// </summary>
[Collection(nameof(UpdateStagingCollection))]
public sealed class UpdateFallbackTests
{
    private const string Version = "99.0.0";

    private static string SetupName => UpdateService.AssetName(Version, UpdateTarget.WindowsInstalled, UpdateService.RuntimeArchitecture());

    private static readonly byte[] SetupBytes = Encoding.UTF8.GetBytes("the setup of 99.0.0");

    public static TheoryData<string> ApiFailures() => new(["rate limited", "429", "server error", "offline"]);

    [Theory]
    [MemberData(nameof(ApiFailures))]
    public async Task When_the_api_cannot_be_asked_the_signed_manifest_answers(string failure)
    {
        var server = Release().Api(failure);
        using var http = new HttpClient(server.Handler);

        var check = await UpdateService.CheckForUpdateAsync(http, UpdateTarget.WindowsInstalled, server.Context(), CancellationToken.None);

        Assert.Equal(UpdateCheckOutcome.Available, check.Outcome);
        Assert.Equal(UpdateSource.Fallback, check.Source);
        var info = check.Update!;
        Assert.Equal(Version, info.Version);
        Assert.Equal(UpdateServer.Url($"v{Version}/{SetupName}"), info.DownloadUrl);
        Assert.Equal(UpdateManifestTests.Sha(SetupBytes), info.Sha256);
        Assert.Equal(UpdateServer.Url($"v{Version}/SHA256SUMS.txt.sig"), info.SignatureUrl);
        Assert.Equal(1, server.Handler.Count("/dl/latest/latest.json.sig"));
        Assert.Contains($"Update available (fallback feed): {Version}", TestDataFolder.ReadLog());
        if (failure == "rate limited")
        {
            // GitHub's limit still decides when the API is asked next.
            Assert.NotNull(check.RetryAfter);
        }
    }

    [Fact]
    public async Task While_the_api_answers_the_manifest_is_not_asked()
    {
        var server = Release().Api("ok");
        using var http = new HttpClient(server.Handler);

        var check = await UpdateService.CheckForUpdateAsync(http, UpdateTarget.WindowsInstalled, server.Context(), CancellationToken.None);

        Assert.Equal(UpdateCheckOutcome.Available, check.Outcome);
        Assert.Equal(UpdateSource.Api, check.Source);
        Assert.Equal(0, server.Handler.Count("latest.json"));
    }

    public static TheoryData<string> UntrustedFeeds() => new(["no signature", "other key", "changed byte", "garbled signature", "no keys", "no manifest", "unparsable"]);

    [Theory]
    [MemberData(nameof(UntrustedFeeds))]
    public async Task An_untrusted_manifest_leaves_the_api_failure_as_the_answer(string bad)
    {
        var server = Release(bad).Api("rate limited");
        using var http = new HttpClient(server.Handler);
        var context = server.Context();
        if (bad == "no keys")
        {
            context = context with { Keys = [] };
        }

        var check = await UpdateService.CheckForUpdateAsync(http, UpdateTarget.WindowsInstalled, context, CancellationToken.None);

        Assert.Equal(UpdateCheckOutcome.Failed, check.Outcome);
        Assert.Equal(UpdateSource.Api, check.Source);
        Assert.Null(check.Update);
        Assert.Contains("403 (rate limited)", check.Message);
        Assert.Equal(0, server.Handler.Count("/dl/v" + Version));
        if (bad == "no keys")
        {
            Assert.Equal(0, server.Handler.Count("latest.json"));
            Assert.Contains("Update fallback: not used, this build carries no update key", TestDataFolder.ReadLog());
        }
    }

    [Fact]
    public async Task A_manifest_of_this_or_an_older_version_is_up_to_date_and_one_without_this_platform_says_so()
    {
        var older = Release(version: "0.0.1").Api("server error");
        using (var http = new HttpClient(older.Handler))
        {
            var check = await UpdateService.CheckForUpdateAsync(http, UpdateTarget.WindowsInstalled, older.Context(), CancellationToken.None);
            Assert.Equal(UpdateCheckOutcome.UpToDate, check.Outcome);
            Assert.Equal(UpdateSource.Fallback, check.Source);
        }

        var noFile = Release().Api("server error");
        using (var http = new HttpClient(noFile.Handler))
        {
            var check = await UpdateService.CheckForUpdateAsync(http, UpdateTarget.MacPackage, noFile.Context(), CancellationToken.None);
            Assert.Equal(UpdateCheckOutcome.UpToDate, check.Outcome);
            Assert.Null(check.Update);
            Assert.Equal(Loc.F("Core.Update.NoFileYet", Version), check.Message);
        }
    }

    [Fact]
    public async Task The_loop_downloads_a_fallback_release_by_tag_after_checking_its_signed_sums()
    {
        var server = Release().Api("rate limited");
        var events = new UpdateTests.Events();
        var options = UpdateTests.Options(server.Context());
        await using (UpdateTests.Loop(server.Handler, events, new UpdateTrigger(), options, autoInstall: true))
        {
            await events.WaitAsync(e => e.Contains("staged " + Version));
        }

        Assert.Equal("checked Available " + Version, events.Log[0]);
        Assert.Equal(1, server.Handler.Count($"/dl/v{Version}/{SetupName}"));
        Assert.Equal(1, server.Handler.Count($"/dl/v{Version}/SHA256SUMS.txt.sig"));
        var log = TestDataFolder.ReadLog();
        Assert.Contains($"Update {Version}: release signature verified (key {UpdateSignature.KeyId(UpdateManifestTests.BackupKey)}).", log);
        Assert.Equal(SetupBytes, File.ReadAllBytes(UpdateService.StagedPath(events.Infos.Single())));
    }

    [Fact]
    public async Task A_fallback_release_whose_sums_are_not_signed_is_not_downloaded()
    {
        var server = Release("unsigned sums").Api("offline");
        var events = new UpdateTests.Events();
        await using (UpdateTests.Loop(server.Handler, events, new UpdateTrigger(), UpdateTests.Options(server.Context()), autoInstall: true))
        {
            await events.WaitAsync(e => e.Any(x => x.StartsWith("failed", StringComparison.Ordinal)));
        }

        Assert.Equal(Loc.F("Core.Update.Unsigned", Version), events.Texts[0]);
        Assert.Equal(0, server.Handler.Count($"/dl/v{Version}/{SetupName}"));
    }

    // ---- Authenticode ----

    [Fact]
    public async Task A_setup_the_authenticode_rule_refuses_is_deleted_and_left_to_a_manual_install()
    {
        var server = Release().Api("ok");
        var events = new UpdateTests.Events();
        const string previous = "98.9.0";
        var oldName = UpdateService.AssetName(previous, UpdateTarget.WindowsInstalled, UpdateService.RuntimeArchitecture());
        var oldPath = UpdateService.StagedPath(new UpdateInfo(previous, oldName, "https://example.invalid/old.exe"));
        Directory.CreateDirectory(Path.GetDirectoryName(oldPath)!);
        File.WriteAllText(oldPath, "previously verified");
        var checkedPaths = new List<string>();
        var options = UpdateTests.Options(server.Context()) with
        {
            Authenticode = (path, _) =>
            {
                checkedPaths.Add(path);
                return false;
            },
        };
        await using (UpdateTests.Loop(server.Handler, events, new UpdateTrigger(), options, autoInstall: true))
        {
            await events.WaitAsync(e => e.Any(x => x.StartsWith("failed", StringComparison.Ordinal)));
        }

        Assert.Equal(Loc.F("Core.Update.PublisherRefused", Version), events.Texts[0]);
        Assert.DoesNotContain(events.Log, x => x.StartsWith("staged", StringComparison.Ordinal));
        // The test loop runs rounds milliseconds apart, so the setup may be fetched and refused more than once before
        // it stops; every refused copy is gone.
        Assert.NotEmpty(checkedPaths);
        Assert.All(checkedPaths, path => Assert.False(File.Exists(path)));
        Assert.Equal("previously verified", File.ReadAllText(oldPath));
        File.Delete(oldPath);
    }

    [Theory]
    [InlineData("NotApplicable", null, false, "", "Allow")]
    [InlineData("Unsigned", null, false, "", "AllowUnsigned")]
    [InlineData("Unsigned", null, true, "", "Refuse")]
    [InlineData("Invalid", null, false, "", "Refuse")]
    [InlineData("Invalid", "Hearthpulse", false, "Hearthpulse", "Refuse")]
    [InlineData("Valid", "Anyone", false, "", "Allow")]
    [InlineData("Valid", "Hearthpulse", true, "Hearthpulse", "Allow")]
    [InlineData("Valid", "Hearthpulse", true, "Other|Hearthpulse", "Allow")]
    [InlineData("Valid", "Someone Else", true, "Hearthpulse", "Refuse")]
    [InlineData("Valid", null, true, "Hearthpulse", "Refuse")]
    public void The_authenticode_verdict_follows_the_policy(string status, string? publisher, bool required, string publishers, string expected)
    {
        var policy = new AuthenticodePolicy(required, publishers.Length == 0 ? [] : publishers.Split('|'));
        var result = new AuthenticodeResult(Enum.Parse<AuthenticodeStatus>(status), publisher);
        Assert.Equal(Enum.Parse<AuthenticodeVerdict>(expected), UpdateAuthenticode.Decide(result, policy));
    }

    [Fact]
    public void The_signature_becomes_required_by_itself_once_signed_builds_ship()
    {
        // Today: no known publisher and an unsigned exe (or not Windows) -> not required, any signer.
        var today = UpdateAuthenticode.PolicyFor(new AuthenticodeResult(AuthenticodeStatus.Unsigned), []);
        Assert.False(today.Required);
        Assert.Empty(today.Publishers);
        Assert.False(UpdateAuthenticode.PolicyFor(new AuthenticodeResult(AuthenticodeStatus.NotApplicable), []).Required);
        Assert.False(UpdateAuthenticode.PolicyFor(new AuthenticodeResult(AuthenticodeStatus.Invalid), []).Required);

        // A signed build: required, and the next setup must come from the same signer.
        var signed = UpdateAuthenticode.PolicyFor(new AuthenticodeResult(AuthenticodeStatus.Valid, "Hearthpulse Dev"), []);
        Assert.True(signed.Required);
        Assert.Equal(["Hearthpulse Dev"], signed.Publishers);

        // A known publisher in the source: required even before this copy is itself signed.
        var known = UpdateAuthenticode.PolicyFor(new AuthenticodeResult(AuthenticodeStatus.Unsigned), ["Hearthpulse Dev"]);
        Assert.True(known.Required);
        Assert.Equal(["Hearthpulse Dev"], known.Publishers);
        Assert.Equal(["Hearthpulse Dev", "Other"],
            UpdateAuthenticode.PolicyFor(new AuthenticodeResult(AuthenticodeStatus.Valid, "Other"), ["Hearthpulse Dev"]).Publishers);

        // The shipped list is empty until the project has a certificate, so the test host's policy is "not required".
        Assert.Empty(UpdateAuthenticode.KnownPublishers);
        Assert.False(UpdateAuthenticode.Current.Required);
    }

    [Fact]
    public void An_unsigned_setup_runs_on_the_ed25519_check_and_is_logged_unless_signatures_are_required()
    {
        if (!OperatingSystem.IsWindows())
        {
            // Authenticode is Windows only: elsewhere every setup is NotApplicable (the verdict table covers it).
            return;
        }

        var path = Path.Combine(TestDataFolder.Path, "unsigned-" + Guid.NewGuid().ToString("N") + ".exe");
        File.WriteAllBytes(path, SetupBytes);
        try
        {
            Assert.Equal(AuthenticodeStatus.Unsigned, UpdateAuthenticode.Check(path).Status);
            Assert.True(UpdateAuthenticode.Allows(path, "98.0.0", new AuthenticodePolicy(false, [])));
            Assert.Contains("Update 98.0.0: the setup is not Authenticode-signed; it runs on the release's verified Ed25519 signature.", TestDataFolder.ReadLog());
            Assert.False(UpdateAuthenticode.Allows(path, "98.0.1", new AuthenticodePolicy(true, ["Hearthpulse Dev"])));
            Assert.Contains("Update 98.0.1 not installed: Authenticode Unsigned", TestDataFolder.ReadLog());
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- Progress, last check, retry ----

    [Fact]
    public async Task A_download_reports_its_progress_from_zero_to_the_full_size()
    {
        var content = new byte[300_000];
        new Random(7).NextBytes(content);
        var server = new UpdateServer().File(SetupName, content);
        var info = new UpdateInfo(Version, SetupName, UpdateServer.Url(SetupName), UpdateManifestTests.Sha(content));
        var reports = new List<UpdateProgress>();
        using var http = new HttpClient(server);

        var path = await UpdateService.DownloadAsync(http, info, reports.Add, CancellationToken.None);
        try
        {
            Assert.NotNull(path);
            Assert.Equal(new UpdateProgress(Version, 0, content.Length), reports[0]);
            Assert.Equal(new UpdateProgress(Version, content.Length, content.Length), reports[^1]);
            Assert.Equal(1.0, reports[^1].Fraction);
            Assert.True(reports.Zip(reports.Skip(1)).All(p => p.First.Received <= p.Second.Received));
        }
        finally
        {
            if (path is not null)
            {
                File.Delete(path);
            }
        }
    }

    [Theory]
    [InlineData(0L, null, null)]
    [InlineData(50L, 100L, 0.5)]
    [InlineData(150L, 100L, 1.0)]
    [InlineData(10L, 0L, null)]
    public void Progress_is_a_fraction_only_when_the_size_is_known(long received, long? total, double? expected) =>
        Assert.Equal(expected, new UpdateProgress(Version, received, total).Fraction);

    [Fact]
    public async Task The_loop_saves_when_it_last_checked_and_reads_it_back()
    {
        var at = new DateTimeOffset(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);
        var context = UpdateTests.Context(now: () => at);
        Assert.Null(LastCheck.Read(context.StateDirectory));

        var events = new UpdateTests.Events();
        await using (UpdateTests.Loop(new UpdateServer().Latest(UpdateServer.Release("0.0.1", [])), events, new UpdateTrigger(), UpdateTests.Options(context), autoInstall: true))
        {
            await events.WaitAsync(e => e.Count >= 1);
        }

        Assert.Equal(at, LastCheck.Read(context.StateDirectory));
    }

    [Fact]
    public void A_last_check_file_that_cannot_be_read_is_never()
    {
        var folder = Path.Combine(TestDataFolder.Path, "last-check-" + Guid.NewGuid().ToString("N"));
        var at = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.FromHours(3));
        LastCheck.Write(folder, at);
        Assert.Equal(at, LastCheck.Read(folder));

        File.WriteAllText(Path.Combine(folder, LastCheck.FileName), "yesterday");
        Assert.Null(LastCheck.Read(folder));
    }

    [Fact]
    public void After_a_failed_round_retry_may_ask_at_once_but_not_past_github_s_limit()
    {
        var now = new DateTimeOffset(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
        var trigger = new UpdateTrigger(() => now);

        Assert.True(trigger.Request());
        trigger.EndCheck(null);
        Assert.False(trigger.Request());

        trigger.EndCheck(null, failed: true);
        Assert.True(trigger.Request());
        trigger.EndCheck(now.AddMinutes(10), failed: true);
        Assert.False(trigger.Request());
    }

    // ---- The fake release ----

    /// <summary>
    /// A release on the fake server: the API reply, the files by tag (v99.0.0/…) and the fallback feed
    /// (latest/latest.json and its .sig), the sums and the manifest signed by the backup key, as releases are.
    /// </summary>
    private static FakeRelease Release(string? bad = null, string version = Version) => new(bad, version);

    private sealed class FakeRelease
    {
        private readonly string _version;
        private readonly List<(string Name, byte[] Content)> _files;

        public FakeRelease(string? bad, string version)
        {
            _version = version;
            var setup = UpdateService.AssetName(version, UpdateTarget.WindowsInstalled, UpdateService.RuntimeArchitecture());
            var sums = Encoding.UTF8.GetBytes($"{UpdateManifestTests.Sha(SetupBytes)}  {setup}\n");
            _files = [(setup, SetupBytes), (UpdateSignature.ChecksumsName, sums)];
            if (bad != "unsigned sums")
            {
                _files.Add((UpdateSignature.SignatureName, Encoding.ASCII.GetBytes(TestEd25519.SignatureText(TestEd25519.BackupSeed, sums))));
            }

            foreach (var (name, content) in _files)
            {
                Handler.File($"v{version}/{name}", content);
            }

            var manifest = Encoding.UTF8.GetBytes(UpdateManifestTests.Manifest(version, _files.Where(f => f.Name != UpdateSignature.SignatureName)));
            var signature = TestEd25519.SignatureText(bad == "other key" ? TestEd25519.StrangerSeed : TestEd25519.BackupSeed, manifest);
            switch (bad)
            {
                case "changed byte":
                    manifest[manifest.Length - 2] = (byte)' ';
                    break;
                case "garbled signature":
                    signature = "A" + signature[1..];
                    break;
                case "unparsable":
                    manifest = "{\"schema\":1}\n"u8.ToArray();
                    signature = TestEd25519.SignatureText(TestEd25519.BackupSeed, manifest);
                    break;
            }

            if (bad != "no manifest")
            {
                Handler.File("latest/" + UpdateManifest.FileName, manifest);
            }

            if (bad != "no signature")
            {
                Handler.File("latest/" + UpdateManifest.SignatureName, signature);
            }
        }

        public UpdateServer Handler { get; } = new();

        /// <summary>The API answers <paramref name="how"/>: "ok", "rate limited", "429", "server error" or "offline".</summary>
        public FakeRelease Api(string how)
        {
            var reset = DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            var version = _version;
            var files = _files;
            Handler.Latest(how switch
            {
                "ok" => () => UpdateServer.Json(ApiReply(version, files)),
                "rate limited" => () => UpdateServer.Status(HttpStatusCode.Forbidden, ("X-RateLimit-Remaining", "0"), ("X-RateLimit-Reset", reset)),
                "429" => () => UpdateServer.Status(HttpStatusCode.TooManyRequests),
                "server error" => () => UpdateServer.Status(HttpStatusCode.InternalServerError),
                _ => () => throw new HttpRequestException("The network to api.github.com is down."),
            });
            return this;
        }

        /// <summary>The build's keys (current and backup) and the fake server's feed addresses.</summary>
        public UpdateContext Context() => UpdateTests.Context(keys: UpdateManifestTests.BothKeys) with
        {
            Feed = new ReleaseFeed(name => UpdateServer.Url("latest/" + name), (tag, name) => UpdateServer.Url(tag + "/" + name)),
        };

        // The API lists the files at their tagged addresses, with GitHub's digests.
        private static string ApiReply(string version, List<(string Name, byte[] Content)> files) =>
            System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["tag_name"] = "v" + version,
                ["draft"] = false,
                ["prerelease"] = false,
                ["body"] = "Notes",
                ["html_url"] = UpdateTests.Page(version),
                ["assets"] = files.Select(f => new Dictionary<string, string>
                {
                    ["name"] = f.Name,
                    ["browser_download_url"] = UpdateServer.Url($"v{version}/{f.Name}"),
                    ["digest"] = "sha256:" + UpdateManifestTests.Sha(f.Content),
                }).ToList(),
            });
    }
}

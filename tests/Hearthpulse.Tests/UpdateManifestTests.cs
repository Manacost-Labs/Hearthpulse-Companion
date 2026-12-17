using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Updates;

namespace Hearthpulse.Tests;

/// <summary>
/// The fallback feed's latest.json and the list of trusted keys: a manifest is read only when its exact bytes carry a
/// signature by one of the build's keys (the current one or the backup), and only when it is exactly schema 1. The
/// signatures come from <see cref="TestEd25519"/>, itself checked against RFC 8032. No network.
/// </summary>
[Collection(nameof(UpdateStagingCollection))]
public sealed class UpdateManifestTests
{
    internal static readonly byte[] CurrentKey = TestEd25519.PublicKey(TestEd25519.CurrentSeed);
    internal static readonly byte[] BackupKey = TestEd25519.PublicKey(TestEd25519.BackupSeed);
    internal static readonly byte[] StrangerKey = TestEd25519.PublicKey(TestEd25519.StrangerSeed);

    /// <summary>What a build carries: update-signing-key.pub lists the current key and the backup.</summary>
    internal static IReadOnlyList<byte[]> BothKeys => [CurrentKey, BackupKey];

    [Fact]
    public void The_test_signer_matches_rfc_8032_test_vector_1_and_the_app_s_verifier()
    {
        var secret = Convert.FromHexString("9d61b19deffd5a60ba844af492ec2cc44449c5697b326919703bac031cae7f60");
        var publicKey = TestEd25519.PublicKey(secret);
        var signature = TestEd25519.Sign(secret, []);

        Assert.Equal("d75a980182b10ab7d54bfed3c964073a0ee172f3daa62325af021a68f707511a", Convert.ToHexStringLower(publicKey));
        Assert.Equal("e5564300c360ac729086e2cc806e828a84877f1eb8e5d974d873e065224901555fb8821590a33bacc61e39701cf9b46bd25bf5f0595bbe24655141438e7a100b",
            Convert.ToHexStringLower(signature));
        Assert.True(Ed25519.Verify(publicKey, [], signature));
        Assert.True(Ed25519.Verify(CurrentKey, "sums"u8, TestEd25519.Sign(TestEd25519.CurrentSeed, "sums"u8)));
    }

    // ---- Several trusted keys ----

    [Fact]
    public void Every_trusted_key_is_tried_and_the_one_that_signed_is_named()
    {
        var data = "abc  Hearthpulse-Setup-99.0.0-win-x64.exe\n"u8.ToArray();
        Assert.Equal(0, UpdateSignature.VerifyingKey(data, TestEd25519.SignatureText(TestEd25519.CurrentSeed, data), BothKeys));
        Assert.Equal(1, UpdateSignature.VerifyingKey(data, TestEd25519.SignatureText(TestEd25519.BackupSeed, data), BothKeys));
        Assert.Equal(-1, UpdateSignature.VerifyingKey(data, TestEd25519.SignatureText(TestEd25519.StrangerSeed, data), BothKeys));
        Assert.NotEqual(UpdateSignature.KeyId(CurrentKey), UpdateSignature.KeyId(BackupKey));
        Assert.Equal(8, UpdateSignature.KeyId(CurrentKey).Length);
    }

    [Fact]
    public void No_key_a_changed_byte_or_a_garbled_signature_verifies_nothing()
    {
        var data = "abc\n"u8.ToArray();
        var signature = TestEd25519.SignatureText(TestEd25519.CurrentSeed, data);
        Assert.Equal(-1, UpdateSignature.VerifyingKey(data, signature, []));
        Assert.Equal(-1, UpdateSignature.VerifyingKey("abd\n"u8, signature, BothKeys));
        Assert.Equal(-1, UpdateSignature.VerifyingKey(data, "not base64!", BothKeys));
        Assert.Equal(-1, UpdateSignature.VerifyingKey(data, null, BothKeys));
        Assert.Equal(-1, UpdateSignature.VerifyingKey(data, Convert.ToBase64String(new byte[64]), BothKeys));
    }

    [Fact]
    public void A_release_signed_by_the_backup_key_reaches_0_15_0_clients_and_one_signed_by_the_current_key_does_not()
    {
        // 0.15.0 trusts only the key marked "signs releases" (the backup key): releases stay signed by it, and newer
        // builds trust both, so the switch to the current key can happen once 0.15.0 is gone.
        var sums = "abc  Hearthpulse-Setup-99.0.0-win-x64.exe\n"u8.ToArray();
        IReadOnlyList<byte[]> client0150 = [BackupKey];
        var byBackup = TestEd25519.SignatureText(TestEd25519.BackupSeed, sums);
        var byCurrent = TestEd25519.SignatureText(TestEd25519.CurrentSeed, sums);

        Assert.True(UpdateSignature.VerifySums(sums, byBackup, client0150));
        Assert.True(UpdateSignature.VerifySums(sums, byBackup, BothKeys));
        Assert.False(UpdateSignature.VerifySums(sums, byCurrent, client0150));
        Assert.True(UpdateSignature.VerifySums(sums, byCurrent, BothKeys));
    }

    // ---- Parse ----

    [Fact]
    public void A_schema_1_manifest_parses_with_its_files_page_and_notes()
    {
        var setup = UpdateTests.Setup("99.0.0");
        var json = Manifest("99.0.0", [(setup, "setup"u8.ToArray()), ("SHA256SUMS.txt", "sums"u8.ToArray())], notes: "## Fixes\n- faster");
        var release = UpdateManifest.Parse(json);

        Assert.NotNull(release);
        Assert.Equal("99.0.0", release.Version);
        Assert.Equal("v99.0.0", release.Tag);
        Assert.Equal(new Uri(UpdateTests.Page("99.0.0")), release.Page);
        Assert.Equal("## Fixes\n- faster", release.Notes);
        Assert.Equal(2, release.Assets.Count);
        Assert.Equal(new UpdateManifest.Asset(setup, 5, Sha("setup"u8.ToArray())), release.Assets[setup]);
    }

    [Fact]
    public void Upper_case_hashes_read_as_lower_case_and_a_foreign_page_is_dropped()
    {
        var json = $$"""{"schema":1,"version":"1.2.3","tag":"v1.2.3","page":"https://example.invalid/x","assets":[{"name":"a.exe","size":1,"sha256":"{{new string('A', 64)}}"}]}""";
        var release = UpdateManifest.Parse(json)!;
        Assert.Equal(new string('a', 64), release.Assets["a.exe"].Sha256);
        Assert.Null(release.Page);
        Assert.Null(release.Notes);
    }

    public static TheoryData<string> BadManifests()
    {
        var sha = new string('a', 64);
        string With(string schema = "1", string version = "\"1.2.3\"", string tag = "\"v1.2.3\"", string assets = "") =>
            $$"""{"schema":{{schema}},"version":{{version}},"tag":{{tag}},"assets":[{{(assets.Length == 0 ? $$"""{"name":"a.exe","size":1,"sha256":"{{sha}}"}""" : assets)}}]}""";

        return new TheoryData<string>(
        [
            "",
            "null",
            "[]",
            "not json",
            With(schema: "2"),
            With(schema: "\"1\""),
            With(schema: "1.5"),
            With(version: "\"1.2\""),
            With(version: "\"1.2.3-beta\"", tag: "\"v1.2.3-beta\""),
            With(version: "null"),
            With(tag: "\"1.2.3\""),
            With(tag: "\"v1.2.4\""),
            With(assets: $$"""{"name":"a.exe","size":1,"sha256":"{{sha}}"},{"name":"a.exe","size":2,"sha256":"{{sha}}"}"""),
            With(assets: $$"""{"name":"a.exe","size":1,"sha256":"{{sha[..63]}}"}"""),
            With(assets: $$"""{"name":"a.exe","size":1,"sha256":"{{new string('g', 64)}}"}"""),
            With(assets: $$"""{"name":"../a.exe","size":1,"sha256":"{{sha}}"}"""),
            With(assets: $$"""{"name":"dir/a.exe","size":1,"sha256":"{{sha}}"}"""),
            With(assets: $$"""{"name":"a.exe","size":-1,"sha256":"{{sha}}"}"""),
            With(assets: $$"""{"name":"a.exe","sha256":"{{sha}}"}"""),
            With(assets: "\"a.exe\""),
            """{"schema":1,"version":"1.2.3","tag":"v1.2.3","assets":{}}""",
            """{"schema":1,"version":"1.2.3","tag":"v1.2.3"}""",
        ]);
    }

    [Theory]
    [MemberData(nameof(BadManifests))]
    public void Anything_but_an_exact_schema_1_manifest_is_refused(string json) =>
        Assert.Null(UpdateManifest.Parse(json));

    // ---- Verify ----

    [Fact]
    public void A_manifest_signed_by_the_current_or_the_backup_key_verifies_and_the_log_names_the_key()
    {
        var bytes = Encoding.UTF8.GetBytes(Manifest("99.0.0", [("a.exe", "a"u8.ToArray())]));

        Assert.Equal("99.0.0", UpdateManifest.Verify(bytes, TestEd25519.SignatureText(TestEd25519.CurrentSeed, bytes), BothKeys)?.Version);
        Assert.Equal("99.0.0", UpdateManifest.Verify(bytes, TestEd25519.SignatureText(TestEd25519.BackupSeed, bytes), BothKeys)?.Version);
        Assert.Contains($"Update fallback: latest.json of 99.0.0 verified (key {UpdateSignature.KeyId(BackupKey)}).", TestDataFolder.ReadLog());
    }

    [Fact]
    public void An_unknown_key_no_keys_a_changed_byte_or_the_sums_signature_is_refused()
    {
        var bytes = Encoding.UTF8.GetBytes(Manifest("99.0.0", [("a.exe", "a"u8.ToArray())]));
        var good = TestEd25519.SignatureText(TestEd25519.CurrentSeed, bytes);

        Assert.Null(UpdateManifest.Verify(bytes, TestEd25519.SignatureText(TestEd25519.StrangerSeed, bytes), BothKeys));
        Assert.Null(UpdateManifest.Verify(bytes, good, []));
        Assert.Null(UpdateManifest.Verify(bytes, null, BothKeys));

        var changed = (byte[])bytes.Clone();
        changed[Array.IndexOf(changed, (byte)'9')] = (byte)'8';
        Assert.Null(UpdateManifest.Verify(changed, good, BothKeys));

        // A valid signature, but of another file (the release's SHA256SUMS.txt): bound to its bytes, so refused.
        Assert.Null(UpdateManifest.Verify(bytes, TestEd25519.SignatureText(TestEd25519.CurrentSeed, "sums"u8), BothKeys));
        Assert.Contains("latest.json.sig does not match latest.json for any of the 2 keys this build trusts; ignored.", TestDataFolder.ReadLog());
    }

    [Fact]
    public void A_signed_file_that_is_not_a_manifest_is_still_refused()
    {
        var bytes = "{\"schema\":2}"u8.ToArray();
        Assert.Null(UpdateManifest.Verify(bytes, TestEd25519.SignatureText(TestEd25519.CurrentSeed, bytes), BothKeys));
        Assert.Contains("is signed (key", TestDataFolder.ReadLog());
    }

    [Fact]
    public void The_update_built_from_a_manifest_downloads_by_tag_with_the_signed_sums_and_the_delta()
    {
        var setup = UpdateTests.Setup("99.0.0");
        var delta = DeltaUpdate.AssetName(UpdateService.CurrentVersion, "99.0.0");
        var release = UpdateManifest.Parse(Manifest("99.0.0",
            [(setup, "setup"u8.ToArray()), (delta, "delta"u8.ToArray()), ("SHA256SUMS.txt", "sums"u8.ToArray())], notes: "**Fixes**"))!;
        var feed = new ReleaseFeed(n => "https://example.invalid/latest/" + n, (t, n) => $"https://example.invalid/{t}/{n}");

        var info = UpdateManifest.ToUpdate(release, UpdateTarget.WindowsInstalled, "x64", string.Empty, UpdateService.CurrentVersion, feed)!;

        Assert.Equal("99.0.0", info.Version);
        Assert.Equal(setup, info.AssetName);
        Assert.Equal($"https://example.invalid/v99.0.0/{setup}", info.DownloadUrl);
        Assert.Equal(Sha("setup"u8.ToArray()), info.Sha256);
        Assert.Equal("https://example.invalid/v99.0.0/SHA256SUMS.txt", info.ChecksumsUrl);
        Assert.Equal("https://example.invalid/v99.0.0/SHA256SUMS.txt.sig", info.SignatureUrl);
        Assert.Equal(new DeltaAsset(delta, $"https://example.invalid/v99.0.0/{delta}", Sha("delta"u8.ToArray())), info.Delta);
        Assert.Equal("Fixes", info.Notes);

        // No file for this platform: no update from the manifest.
        Assert.Null(UpdateManifest.ToUpdate(release, UpdateTarget.MacPackage, "arm64", string.Empty, UpdateService.CurrentVersion, feed));
        // The delta is the installed Windows app's only.
        Assert.Null(UpdateManifest.ToUpdate(release, UpdateTarget.WindowsPortable, "x64", string.Empty, UpdateService.CurrentVersion, feed));
    }

    internal static string Sha(byte[] content) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(content));

    /// <summary>A latest.json as installer/release-manifest.py writes it (compact, sorted files, a trailing newline).</summary>
    internal static string Manifest(string version, IEnumerable<(string Name, byte[] Content)> files, string? notes = "Fixes") =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["schema"] = 1,
            ["version"] = version,
            ["tag"] = "v" + version,
            ["page"] = UpdateTests.Page(version),
            ["notes"] = notes,
            ["assets"] = files.OrderBy(f => f.Name, StringComparer.Ordinal)
                .Select(f => new Dictionary<string, object> { ["name"] = f.Name, ["size"] = f.Content.LongLength, ["sha256"] = Sha(f.Content) })
                .ToList(),
        }) + "\n";
}

using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hearthpulse.Core.Updates;

/// <summary>
/// The fallback feed: a small latest.json attached to every release (installer/release-manifest.py writes it in the
/// release workflow) and its Ed25519 signature latest.json.sig, made with the same key as SHA256SUMS.txt.sig. Asked
/// through GitHub's releases/latest/download redirect only when the API could not be asked (no network to it, its
/// rate limit, an error): the API stays the source. Fail closed: a build without keys never uses the feed, and a
/// manifest is read only once its signature checks out with one of the trusted keys.
/// <code>
/// {"schema":1,"version":"0.17.0","tag":"v0.17.0","page":"https://github.com/…/releases/tag/v0.17.0",
///  "notes":"markdown","assets":[{"name":"Hearthpulse-Setup-0.17.0-win-x64.exe","size":123,"sha256":"…"}]}
/// </code>
/// </summary>
internal static partial class UpdateManifest
{
    public const string FileName = "latest.json";

    public const string SignatureName = "latest.json.sig";

    public const int Schema = 1;

    /// <summary>One release file the manifest lists.</summary>
    public sealed record Asset(string Name, long Size, string Sha256);

    /// <summary>A manifest that parsed and passed its checks.</summary>
    public sealed record Release(string Version, string Tag, Uri? Page, string? Notes, IReadOnlyDictionary<string, Asset> Assets);

    /// <summary>
    /// Reads a manifest; null for anything not exactly schema 1 with a dotted version, the tag "v&lt;version&gt;" and
    /// assets of plain file names with a 64-hex SHA-256. Never throws.
    /// </summary>
    public static Release? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.Number
                || !schema.TryGetInt32(out var number) || number != Schema)
            {
                return null;
            }

            var version = Text(root, "version");
            var tag = Text(root, "tag");
            if (!VersionPattern().IsMatch(version) || tag != "v" + version
                || !root.TryGetProperty("assets", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var assets = new Dictionary<string, Asset>(StringComparer.Ordinal);
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                var name = Text(item, "name");
                var sha = Text(item, "sha256").ToLowerInvariant();
                if (!NamePattern().IsMatch(name) || sha.Length != 64 || !sha.All(Uri.IsHexDigit)
                    || !item.TryGetProperty("size", out var size) || size.ValueKind != JsonValueKind.Number
                    || !size.TryGetInt64(out var bytes) || bytes < 0 || !assets.TryAdd(name, new Asset(name, bytes, sha)))
                {
                    return null;
                }
            }

            var notes = Text(root, "notes");
            return new Release(version, tag, ReleaseNotes.Page(Text(root, "page")), notes.Length == 0 ? null : notes, assets);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The update this copy would take from a manifest, built as <see cref="UpdateService.ParseLatest(string?, UpdateTarget, string, string)"/>
    /// builds it from the API: the platform's file with the manifest's SHA-256 and the release's own download address
    /// (by tag, so a release published meanwhile cannot swap it), the delta when listed, the notes and the signed sums.
    /// </summary>
    public static UpdateInfo? ToUpdate(Release release, UpdateTarget target, string architecture, string linuxFlavor, string installedVersion, ReleaseFeed feed)
    {
        var wanted = UpdateService.AssetName(release.Version, target, architecture, linuxFlavor);
        if (!release.Assets.TryGetValue(wanted, out var asset))
        {
            return null;
        }

        string Url(string name) => feed.Tagged(release.Tag, name);
        var deltaName = target == UpdateTarget.WindowsInstalled ? DeltaUpdate.AssetName(installedVersion, release.Version) : null;
        var delta = deltaName is not null && release.Assets.TryGetValue(deltaName, out var d) ? new DeltaAsset(d.Name, Url(d.Name), d.Sha256) : null;
        return new UpdateInfo(release.Version, wanted, Url(wanted), asset.Sha256, delta)
        {
            Notes = ReleaseNotes.ToPlainText(release.Notes),
            PageUrl = release.Page,
            ChecksumsUrl = Url(UpdateSignature.ChecksumsName),
            SignatureUrl = Url(UpdateSignature.SignatureName),
        };
    }

    /// <summary>
    /// Reads and checks the newest release's manifest. Null with the reason in the log when it is missing, cannot be
    /// fetched, is not signed by a trusted key or does not parse.
    /// </summary>
    public static async Task<Release?> FetchAsync(HttpClient http, UpdateContext context, CancellationToken cancellationToken)
    {
        if (context.Keys.Count == 0)
        {
            Diag.Info("Update fallback: not used, this build carries no update key to check latest.json with.");
            return null;
        }

        byte[]? manifest;
        byte[]? signature;
        try
        {
            manifest = await UpdateSignature.FetchAsync(http, context.Feed.Latest(FileName), cancellationToken).ConfigureAwait(false);
            signature = manifest is null ? null : await UpdateSignature.FetchAsync(http, context.Feed.Latest(SignatureName), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            Diag.Info($"Update fallback: {FileName} could not be downloaded ({ex.Message}).");
            return null;
        }

        if (manifest is null || signature is null)
        {
            Diag.Info($"Update fallback: {(manifest is null ? FileName : SignatureName)} is missing or too large.");
            return null;
        }

        return Verify(manifest, Encoding.ASCII.GetString(signature), context.Keys);
    }

    /// <summary>The manifest when <paramref name="signatureText"/> is a trusted key's signature over its exact bytes; null otherwise.</summary>
    public static Release? Verify(byte[] manifest, string? signatureText, IReadOnlyList<byte[]> keys)
    {
        var key = UpdateSignature.VerifyingKey(manifest, signatureText, keys);
        if (key < 0)
        {
            Diag.Info($"Update fallback: {SignatureName} does not match {FileName} for any of the {keys.Count} keys this build trusts; ignored.");
            return null;
        }

        string text;
        try
        {
            text = new UTF8Encoding(false, true).GetString(manifest);
        }
        catch (DecoderFallbackException)
        {
            Diag.Info($"Update fallback: {FileName} is not UTF-8; ignored.");
            return null;
        }

        var release = Parse(text);
        Diag.Info(release is null
            ? $"Update fallback: {FileName} is signed (key {UpdateSignature.KeyId(keys[key])}) but not a schema {Schema} manifest; ignored."
            : $"Update fallback: {FileName} of {release.Version} verified (key {UpdateSignature.KeyId(keys[key])}).");
        return release;
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    [GeneratedRegex(@"^[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();

    // A plain file name as the release workflow uploads it: no path, no "..", nothing a URL would need escaped.
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._+-]{0,199}$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();
}

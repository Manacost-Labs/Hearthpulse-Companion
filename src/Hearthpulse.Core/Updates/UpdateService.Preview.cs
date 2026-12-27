using System.Text.Json;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Core.Updates;

public enum PreviewChannel
{
    Stable,
    Beta,
    Nightly,
}

public static partial class UpdateService
{
    // Installer versions stay numeric and unique across channels. Only the signed preview notes
    // and GitHub's prerelease flag together can opt a build into preview notifications.
    internal static string? PreviewTag(string json, PreviewChannel channel)
    {
        if (channel is not (PreviewChannel.Beta or PreviewChannel.Nightly))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException();
        }

        string? best = null;
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !GetBool(item, "prerelease")
                || !item.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False)
            {
                continue;
            }

            var tag = GetString(item, "tag_name");
            if (tag.Length is < 6 or > 18 || tag[0] != 'v' || !Version.TryParse(tag.AsSpan(1), out var version)
                || version.Build < 0 || version.Revision >= 0 || tag != "v" + version
                || GetString(item, "name") != $"Hearthpulse {channel} {version}")
            {
                continue;
            }

            if (IsNewer(tag) && (best is null || CompareVersions(tag, best) > 0))
            {
                best = tag;
            }
        }

        return best;
    }

    private static async Task<UpdateCheck> CheckPreviewAsync(HttpClient http, UpdateTarget target, UpdateContext context,
        UpdateCheck stable, CancellationToken cancellationToken)
    {
        var channel = context.Preview();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var response = await http.GetAsync($"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases?per_page=30", timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return FailedAnswer(response, context.Now());
            }

            var tag = PreviewTag(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false), channel);
            if (tag is null)
            {
                return stable;
            }

            var feed = context.Feed with { Latest = name => context.Feed.Tagged(tag, name) };
            var release = await UpdateManifest.FetchAsync(http, context with { Feed = feed }, timeout.Token).ConfigureAwait(false);
            if (context.Preview() != channel)
            {
                return stable;
            }

            if (release?.Tag == tag && release.Page?.AbsoluteUri == $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/{tag}"
                && release.Notes?.StartsWith($"## Hearthpulse {channel} {release.Version}\n", StringComparison.Ordinal) == true
                && UpdateManifest.ToUpdate(release, target, RuntimeArchitecture(), LinuxFlavor(), CurrentVersion, feed) is { } info)
            {
                return UpdateCheck.Of(UpdateCheckOutcome.Available, info with { Channel = channel, Delta = null },
                    () => Loc.F("Core.Update.Available", $"{channel} {info.Version}"));
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            Diag.Info($"Preview check: {ex.Message}");
        }

        return UpdateCheck.Of(UpdateCheckOutcome.Failed, null, () => Loc.T("Settings.About.ChannelFailed"));
    }
}

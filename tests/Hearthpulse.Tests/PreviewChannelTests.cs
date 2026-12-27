using System.Text;
using Hearthpulse.Core;
using Hearthpulse.Core.Updates;

namespace Hearthpulse.Tests;

[Collection(nameof(UpdateStagingCollection))]
public sealed class PreviewChannelTests
{
    private const string Releases = """
        [
          {"name":"Hearthpulse Beta 99.0.2","draft":false,"prerelease":true,"tag_name":"v99.0.2"},
          {"name":"Hearthpulse Nightly 99.0.3","draft":false,"prerelease":true,"tag_name":"v99.0.3"},
          {"name":"Hearthpulse Beta 99.0.4","draft":true,"prerelease":true,"tag_name":"v99.0.4"},
          {"name":"Hearthpulse Beta 99.0.5","draft":false,"prerelease":false,"tag_name":"v99.0.5"},
          {"name":"Hearthpulse Beta 99.0.6","draft":false,"prerelease":true,"tag_name":"v99.0.6-beta.1"},
          {"name":"Hearthpulse Beta 99.0.1","draft":false,"prerelease":true,"tag_name":"v99.0.1"}
        ]
        """;

    [Fact]
    public void Stable_is_the_default_and_previews_never_cross_channels()
    {
        Assert.Equal(PreviewChannel.Stable, AppSettings.FromJson("{}").PreviewChannel);
        Assert.Null(UpdateService.PreviewTag(Releases, PreviewChannel.Stable));
        Assert.Equal("v99.0.2", UpdateService.PreviewTag(Releases, PreviewChannel.Beta));
        Assert.Equal("v99.0.3", UpdateService.PreviewTag(Releases, PreviewChannel.Nightly));
    }

    [Theory]
    [InlineData("Beta", true, true)]
    [InlineData("Nightly", true, false)]
    [InlineData("Beta", false, false)]
    public async Task Only_a_signed_matching_preview_can_notify(string channel, bool trusted, bool available)
    {
        const string version = "99.0.2";
        var file = UpdateService.AssetName(version, UpdateTarget.WindowsInstalled, "x64");
        var json = UpdateManifestTests.Manifest(version, [(file, "setup"u8.ToArray())], $"## Hearthpulse {channel} {version}\n\nNotes")
            .Replace("Zulut30/Hearthpulse_App", "Manacost-Labs/Hearthpulse-Companion", StringComparison.Ordinal);
        var bytes = Encoding.UTF8.GetBytes(json);
        var signature = TestEd25519.SignatureText(trusted ? TestEd25519.BackupSeed : TestEd25519.StrangerSeed, bytes);
        using var server = new UpdateServer();
        server.Latest("""{"tag_name":"v0.0.1","assets":[]}""").Latest(Releases)
            .File("v99.0.2/latest.json", bytes).File("v99.0.2/latest.json.sig", signature);
        using var http = new HttpClient(server);
        var context = UpdateTests.Context(keys: UpdateManifestTests.BothKeys) with
        {
            Preview = () => PreviewChannel.Beta,
            Feed = new ReleaseFeed(UpdateServer.Url, (tag, name) => UpdateServer.Url(tag + "/" + name)),
        };
        var check = await UpdateService.CheckForUpdateAsync(http, UpdateTarget.WindowsInstalled, context, CancellationToken.None);
        Assert.Equal(available ? UpdateCheckOutcome.Available : UpdateCheckOutcome.Failed, check.Outcome);
        Assert.Equal(available, check.Update?.IsPreview == true);
        Assert.Null(check.Update?.Delta);
    }
}

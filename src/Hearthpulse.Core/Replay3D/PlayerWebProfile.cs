namespace Hearthpulse.Core.Replay3D;

/// <summary>
/// The profile folder of the 3D replay's web view on Windows (WebView2, <c>cache/webview2</c>). The page comes from the
/// app's own server at a new port and token on every start, so nothing the browser keeps is ever read again after a
/// restart: it is told to keep next to nothing, and a profile that grew all the same is dropped by
/// <see cref="CacheCleanup"/> as a whole (the player keeps no settings in it).
/// </summary>
public static class PlayerWebProfile
{
    /// <summary>
    /// The browser's switches: the disk cache of pages at its smallest (the files are on this disk already, some 20 MB per
    /// replay were written again), and no downloads of browser components the page does not use (tracking lists, speech
    /// recognition, certificate lists; links open in the player's own browser).
    /// </summary>
    public const string BrowserArguments = "--disk-cache-size=1 --disable-component-update";

    public static string Folder => Path.Combine(AppPaths.Cache, CacheCleanup.WebProfile);
}

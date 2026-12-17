using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Hearthpulse.Core.Replay3D;

/// <summary>
/// The app's colours and corners for the player's page (<c>docs/replay-3d.md</c>, "In the app's colours"), read by the
/// view from the active theme's resources: each colour a CSS value (<c>#rrggbb</c>, <c>#rrggbbaa</c> when not opaque),
/// the corner radius whole pixels from 0 to 16 (the player drops anything else). The board itself is never recoloured.
/// </summary>
public sealed record ReplayPlayerTheme(
    string Bg,
    string Surface,
    string Border,
    string Text,
    string Muted,
    string Accent,
    string AccentText,
    int Radius)
{
    /// <summary>A theme colour as CSS: <c>#rrggbb</c>, with the alpha after it only when it is not opaque.</summary>
    public static string Css(byte a, byte r, byte g, byte b) => a == 255
        ? string.Create(CultureInfo.InvariantCulture, $"#{r:x2}{g:x2}{b:x2}")
        : string.Create(CultureInfo.InvariantCulture, $"#{r:x2}{g:x2}{b:x2}{a:x2}");

    /// <summary>A corner radius as the player takes it: whole pixels, 0 to 16.</summary>
    public static int RadiusOf(double radius) =>
        double.IsFinite(radius) ? (int)Math.Clamp(Math.Round(radius), 0, 16) : 0;

    /// <summary>The colour tokens by the names the page reads, in a fixed order (the query and the message use the same).</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Colors =>
    [
        new("bg", Bg),
        new("surface", Surface),
        new("border", Border),
        new("text", Text),
        new("muted", Muted),
        new("accent", Accent),
        new("accentText", AccentText),
    ];

    /// <summary>Every token as the address carries it: the colours, then <c>radius</c> (a bare number).</summary>
    public IReadOnlyList<KeyValuePair<string, string>> Tokens =>
    [
        .. Colors,
        new("radius", RadiusOf(Radius).ToString(CultureInfo.InvariantCulture)),
    ];
}

/// <summary>
/// The page's layout as <see cref="ReplayEmbed.ChromeScript"/> reads it, in CSS pixels: the height outside the board,
/// the board area's width, and the page's own size (0 by 0 when not read).
/// </summary>
public readonly record struct PageChrome(double Chrome, double StageWidth, double PageWidth = 0, double PageHeight = 0)
{
    /// <summary>
    /// Whether the page was laid out at the view's size when read (a page read mid-resize has the old size, and its
    /// board area the old width); a read without the page's size is taken as it is.
    /// </summary>
    public bool Fits(double width, double height) =>
        PageWidth <= 0 || (Math.Abs(PageWidth - width) < 2 && Math.Abs(PageHeight - height) < 2);

    /// <summary>The board area's side margins on a view <paramref name="width"/> wide.</summary>
    public double Sides(double width) => Math.Max(0, (PageWidth > 0 ? PageWidth : width) - StageWidth);
}

/// <summary>
/// The player's page as the app embeds it (<c>docs/replay-3d.md</c>, "In the app's colours"): <c>embed=app</c> (no page
/// header, the board the page's width, a compact bar) with the theme's tokens in the address, and the two messages the
/// app sends a page already open: the theme after a change, and a step to go to. A player that does not know them
/// ignores the parameters and the messages; the app then opens the page again at the step (the view's fallback).
/// </summary>
public static class ReplayEmbed
{
    /// <summary>The <c>embed</c> parameter's value for a page inside the app.</summary>
    public const string Mode = "app";

    public const string ThemeType = "hp-replay-theme";
    public const string GoToType = "hp-replay-goto";

    /// <summary>
    /// The page address for the app: <c>embed=app</c>, <c>turnlist=0</c> (the app lists the turns itself, from the page's
    /// ready message, so the player hides its own list; its turn keys and arrows stay) and the theme's tokens (replacing
    /// any already there).
    /// </summary>
    public static Uri Embedded(Uri page, ReplayPlayerTheme? theme)
    {
        var set = new List<KeyValuePair<string, string?>> { new("embed", Mode), new("turnlist", "0") };
        if (theme is not null)
        {
            set.AddRange(theme.Tokens.Select(t => new KeyValuePair<string, string?>(t.Key, t.Value)));
        }

        return With(page, set);
    }

    /// <summary>The page address at <paramref name="step"/> (from 0; left out at 0, as the server writes it).</summary>
    public static Uri WithStep(Uri page, int step) =>
        With(page, [new KeyValuePair<string, string?>("step", step > 0 ? step.ToString(CultureInfo.InvariantCulture) : null)]);

    /// <summary>The step in a page address (its <c>step</c> parameter), 0 without one.</summary>
    public static int StepOf(Uri page)
    {
        foreach (var (key, value) in Pairs(page))
        {
            if (string.Equals(key, "step", StringComparison.Ordinal)
                && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var step))
            {
                return step;
            }
        }

        return 0;
    }

    /// <summary>
    /// <c>{"type":"hp-replay-theme","tokens":{"bg":"#101114",…,"radius":0}}</c>: the whole theme (a token left out goes
    /// back to the player's Graphite).
    /// </summary>
    public static string ThemeMessage(ReplayPlayerTheme theme)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("type", ThemeType);
            json.WriteStartObject("tokens");
            foreach (var (key, value) in theme.Colors)
            {
                json.WriteString(key, value);
            }

            json.WriteNumber("radius", ReplayPlayerTheme.RadiusOf(theme.Radius));

            json.WriteEndObject();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary><c>{"type":"hp-replay-goto","step":12}</c>.</summary>
    public static string GoToMessage(int step) =>
        string.Create(CultureInfo.InvariantCulture, $"{{\"type\":\"{GoToType}\",\"step\":{Math.Max(0, step)}}}");

    /// <summary>
    /// The script that hands a message to the page through the player's own entry, <c>window.hpReplay.message</c>: for a
    /// web view without a channel to the page (Avalonia's; WPF's WebView2 posts it). A player without the entry (an
    /// older one) is left alone. <paramref name="message"/> is JSON the app wrote (<see cref="ThemeMessage"/>,
    /// <see cref="GoToMessage"/>).
    /// </summary>
    public static string MessageScript(string message) =>
        "(() => { const p = window.hpReplay; if (p && typeof p.message === 'function') p.message(" + message + "); })()";

    /// <summary>
    /// The page's height outside its board (header, bar, notice), the board area's width and the page's own size, in CSS
    /// pixels (the app's device-independent ones): <c>"205,1180,1180,869"</c>, or an empty string before the player is
    /// on the page.
    /// </summary>
    public const string ChromeScript =
        "(() => { const s = document.querySelector('.hp-stage'); if (!s) return ''; const r = s.getBoundingClientRect();"
        + " return [Math.round(innerHeight - r.height), Math.round(r.width), innerWidth, innerHeight].join(','); })()";

    /// <summary>The page's chrome before it was measured: the player's bar and notice without <c>embed=app</c>.</summary>
    public const double DefaultChrome = 200;

    private const double MaxChrome = 480;

    /// <summary>
    /// What <see cref="ChromeScript"/> returned (the web view's JSON of it, a quoted string): the chrome, the board
    /// area's width and the page's size (0 by 0 from a script that did not give it), or null when the page has no player
    /// yet or the numbers are out of reason.
    /// </summary>
    public static PageChrome? ChromeOf(string? result)
    {
        var parts = (result ?? string.Empty).Trim().Trim('"').Split(',');
        if (parts.Length is not (2 or 4))
        {
            return null;
        }

        var numbers = new double[4];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i]) || !double.IsFinite(numbers[i]))
            {
                return null;
            }
        }

        return numbers[0] is >= 0 and <= MaxChrome && numbers[1] > 0 && numbers[2] >= 0 && numbers[3] >= 0
            ? new PageChrome(numbers[0], numbers[1], numbers[2], numbers[3])
            : null;
    }

    /// <summary>
    /// The height of the page in the Replay tab for <paramref name="width"/>: the board at 16:9 across the page's width
    /// less its side margins (<paramref name="sides"/>; no strips at the board's sides) and the page's own bar under it.
    /// </summary>
    public static double InlineHeight(double width, double chrome, double sides = 0) =>
        Math.Round(Math.Max(0, width - Math.Clamp(sides, 0, width / 4)) * 9 / 16 + Math.Clamp(chrome, 0, MaxChrome));

    /// <summary>The message the app's script sends from the page for a key that is the app's (Esc, Alt+Left, Ctrl+Tab).</summary>
    public const string HostKeyType = "hp-host-key";

    /// <summary>
    /// For a web view that keeps every key (Avalonia's): Esc (outside full screen), Alt+Left and Ctrl+Tab are handed to
    /// the app through Avalonia's bridge as <c>{type:'hp-host-key', key}</c>; the page keeps all the others. Run once
    /// per page; a page without the bridge is left alone.
    /// </summary>
    public const string HostKeysScript =
        "(() => { if (window.__hpHostKeys) return; window.__hpHostKeys = true;"
        + " document.addEventListener('keydown', e => {"
        + " const bridge = window.external && window.external.invokeCSharpAction; if (typeof bridge !== 'function') return;"
        + " const plain = !e.ctrlKey && !e.altKey && !e.shiftKey && !e.metaKey;"
        + " const key = e.key === 'Escape' && plain && !document.fullscreenElement ? 'Escape'"
        + " : e.key === 'ArrowLeft' && e.altKey && !e.ctrlKey ? 'AltLeft'"
        + " : e.key === 'Tab' && e.ctrlKey && !e.altKey ? (e.shiftKey ? 'CtrlShiftTab' : 'CtrlTab') : null;"
        + " if (!key) return; e.preventDefault();"
        + " bridge.call(window.external, JSON.stringify({ type: '" + HostKeyType + "', key }));"
        + " }); })()";

    /// <summary>The key of a <c>hp-host-key</c> message (<c>Escape</c>, <c>AltLeft</c>, <c>CtrlTab</c>, <c>CtrlShiftTab</c>), else null.</summary>
    public static string? HostKeyOf(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 256)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.String)
            {
                var inner = root.GetString();
                return inner is not null && inner.StartsWith('{') ? HostKeyOf(inner) : null;
            }

            return root.ValueKind == JsonValueKind.Object
                   && root.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && type.GetString() == HostKeyType
                   && root.TryGetProperty("key", out var key) && key.ValueKind == JsonValueKind.String
                   && key.GetString() is "Escape" or "AltLeft" or "CtrlTab" or "CtrlShiftTab"
                ? key.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The address with each parameter set to its value (a null value removes it), the others kept in order.</summary>
    private static Uri With(Uri page, IReadOnlyList<KeyValuePair<string, string?>> set)
    {
        var keys = set.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var kept = page.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => !keys.Contains(Uri.UnescapeDataString(part.Split('=', 2)[0])));
        var added = set.Where(p => p.Value is not null).Select(p => Uri.EscapeDataString(p.Key) + "=" + Uri.EscapeDataString(p.Value!));
        var builder = new UriBuilder(page) { Query = string.Join('&', kept.Concat(added)) };
        return builder.Uri;
    }

    private static IEnumerable<(string Key, string Value)> Pairs(Uri page) =>
        page.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(part =>
        {
            var pair = part.Split('=', 2);
            return (Uri.UnescapeDataString(pair[0]), pair.Length > 1 ? Uri.UnescapeDataString(pair[1]) : string.Empty);
        });
}

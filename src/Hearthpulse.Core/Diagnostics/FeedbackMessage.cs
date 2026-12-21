using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hearthpulse.Core.Diagnostics;

/// <summary>What a feedback message is about: the site's <c>kind</c>.</summary>
public enum FeedbackKind
{
    /// <summary>Something does not work.</summary>
    Bug,

    /// <summary>A number, a card or a name the app shows is wrong.</summary>
    Data,

    /// <summary>A wish.</summary>
    Idea,
}

/// <summary>
/// A feedback message as hearthpulse.net takes it (docs/report-a-problem.md, "Feedback"): what the player wrote and,
/// if they gave one, where to answer; the app and the system; with "Attach technical data" also the page that was open
/// and the tail of Hearthpulse's log, cleaned as the diagnostics archive's copy is. <see cref="Build"/> keeps it inside
/// the site's limits.
/// </summary>
public sealed partial record FeedbackMessage(
    int V,
    string App,
    string Id,
    string Version,
    string Ui,
    string Os,
    string Language,
    string Kind,
    string Message,
    string? Contact,
    string? Page,
    string? Diagnostics,
    string At)
{
    /// <summary>The longest text the site takes, in characters.</summary>
    public const int MaxMessage = 4000;

    /// <summary>The longest contact line the site takes.</summary>
    public const int MaxContact = 200;

    /// <summary>How many lines of the log go with "Attach technical data".</summary>
    public const int LogLines = 200;

    /// <summary>The site takes 48 KB of diagnostics; counted in UTF-8 bytes, a kilobyte as 1000, to fit either reading.</summary>
    internal const int MaxDiagnosticsBytes = 48_000;

    /// <summary>The site takes a body of 64 KB: past this the log loses its oldest lines.</summary>
    internal const int MaxBodyBytes = 64_000;

    /// <summary>The end of the log that is read to find its last lines.</summary>
    private const int LogReadBytes = 256 * 1024;

    // Cyrillic and the scrubber's <marks> as they are, not \u escapes six times their size: the body has a byte limit.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>
    /// The message ready to send. <paramref name="id"/> is the app's UUID for it (a resend carries the same one);
    /// <paramref name="page"/> and <paramref name="log"/> are null without "Attach technical data". The text is trimmed
    /// and cut to the site's limits, a page name the site would refuse is left out, and the log loses its oldest lines
    /// until the whole body fits.
    /// </summary>
    public static FeedbackMessage Build(
        string id, FeedbackKind kind, string message, string? contact, string? page, string? log, string ui, string version, string language, DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        var built = new FeedbackMessage(
            1,
            "hearthpulse",
            id,
            Cut(version, 32),
            ui,
            Cut($"{RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture}", 120),
            Cut(language, 16),
            kind switch { FeedbackKind.Data => "data", FeedbackKind.Idea => "idea", _ => "bug" },
            Cut(message.ReplaceLineEndings("\n").Trim(), MaxMessage),
            NullIfEmpty(Cut((contact ?? string.Empty).ReplaceLineEndings(" ").Trim(), MaxContact)),
            page is not null && PageName().IsMatch(page) ? page : null,
            NullIfEmpty(Tail(log ?? string.Empty, MaxDiagnosticsBytes)),
            utcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));

        // The log gives way to the text. Escaping makes it larger in the body than its own size, hence the margin.
        while (built.Diagnostics is { } diagnostics)
        {
            var over = Encoding.UTF8.GetByteCount(built.ToJson()) - MaxBodyBytes;
            if (over <= 0)
            {
                break;
            }

            built = built with { Diagnostics = NullIfEmpty(Tail(diagnostics, Encoding.UTF8.GetByteCount(diagnostics) - over - 512)) };
        }

        return built;
    }

    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>
    /// The last <see cref="LogLines"/> lines of Hearthpulse's log in <paramref name="dataFolder"/>, cleaned as the
    /// archive's copy is (<see cref="ArchiveScrubber.Own"/>: tokens, e-mails, BattleTags, the home folder, the account
    /// name). Null when there is no log, it cannot be read, or the cleaning did not finish: nothing goes uncleaned.
    /// </summary>
    public static string? LogTail(string dataFolder)
    {
        var path = Path.Combine(dataFolder, DiagnosticsBundle.AppLogFile);
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            string text;
            bool cut;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var bytes = new byte[(int)Math.Min(stream.Length, LogReadBytes)];
                cut = stream.Length > bytes.Length;
                stream.Position = stream.Length - bytes.Length;
                text = Encoding.UTF8.GetString(bytes, 0, stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false));
            }

            var lines = text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            // A read that starts inside the file starts inside a line: that piece goes.
            var tail = lines.Skip(Math.Max(cut ? 1 : 0, lines.Length - LogLines));
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var scrubber = new ArchiveScrubber(profile, DiagnosticsBundle.ShortForm(profile), Environment.UserName);
            return NullIfEmpty(scrubber.Own(string.Join('\n', tail)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or RegexMatchTimeoutException)
        {
            Diag.Info($"feedback: the log is not attached ({ex.GetType().Name})");
            return null;
        }
    }

    /// <summary>The newest whole lines of <paramref name="text"/> that fit <paramref name="maxBytes"/> of UTF-8.</summary>
    internal static string Tail(string text, int maxBytes)
    {
        if (Encoding.UTF8.GetByteCount(text) <= maxBytes)
        {
            return text;
        }

        var start = text.Length;
        var bytes = 0;
        while (start > 0)
        {
            var lineStart = start < 2 ? 0 : text.LastIndexOf('\n', start - 2) + 1;
            bytes += Encoding.UTF8.GetByteCount(text.AsSpan(lineStart, start - lineStart));
            if (bytes > maxBytes)
            {
                break;
            }

            start = lineStart;
        }

        return text[start..];
    }

    private static string? NullIfEmpty(string text) => text.Length > 0 ? text : null;

    /// <summary>At most <paramref name="max"/> characters, never half of a surrogate pair.</summary>
    private static string Cut(string text, int max) =>
        text.Length <= max ? text : text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];

    // The site's rule for a page name; an empty one says nothing and goes as null.
    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,40}$", RegexOptions.CultureInvariant)]
    private static partial Regex PageName();
}

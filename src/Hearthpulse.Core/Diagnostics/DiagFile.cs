using System.Globalization;

namespace Hearthpulse.Core.Diagnostics;

/// <summary>
/// The file behind <see cref="Diag"/>: appends lines and keeps one earlier file. State reports of an app at rest say the
/// same thing every 15 seconds; they are held in memory and written once in <see cref="RestInterval"/>, or right before the
/// next other line, so an error still has under it what every part was doing just before (docs/local-data.md).
/// </summary>
internal sealed class DiagFile(string path, long maxBytes = DiagFile.DefaultMaxBytes, TimeProvider? time = null)
{
    /// <summary>The file is put aside as <c>.old.log</c> past this: about 14 hours of a running game, weeks at rest.</summary>
    public const long DefaultMaxBytes = 2 * 1024 * 1024;

    /// <summary>How often a part at rest is written.</summary>
    public static readonly TimeSpan RestInterval = TimeSpan.FromMinutes(10);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _gate = new();

    /// <summary>The newest report of each part that was not written, with the time it was made.</summary>
    private readonly SortedList<string, string> _held = new(StringComparer.Ordinal);

    /// <summary>Parts whose last written report was of rest.</summary>
    private readonly HashSet<string> _resting = new(StringComparer.Ordinal);

    private long _writtenAt;

    public void Write(string level, string message)
    {
        lock (_gate)
        {
            Append(Line(level, message));
        }
    }

    /// <summary>A regular report of <paramref name="part"/>; <paramref name="active"/> when it did something since the last one.</summary>
    public void WriteState(string part, bool active, string message)
    {
        lock (_gate)
        {
            _held.Remove(part);
            var line = Line("DEBUG", message);
            // The first report at rest is written too: the log shows when the part went quiet.
            var stillResting = !active && !_resting.Add(part);
            if (active)
            {
                _resting.Remove(part);
            }

            if (stillResting && _time.GetElapsedTime(_writtenAt) < RestInterval)
            {
                _held[part] = line;
                return;
            }

            Append(line);
        }
    }

    private string Line(string level, string message) =>
        string.Create(CultureInfo.InvariantCulture, $"{_time.GetLocalNow():yyyy-MM-dd HH:mm:ss.fff} {level} {message}{Environment.NewLine}");

    private void Append(string line)
    {
        _writtenAt = _time.GetTimestamp();
        var text = _held.Count == 0 ? line : string.Concat(_held.Values.Order(StringComparer.Ordinal)) + line;
        _held.Clear();
        try
        {
            var file = new FileInfo(path);
            if (file.Exists && file.Length > maxBytes)
            {
                // The previous file is kept, so a long session never loses the start of a problem.
                File.Move(path, Path.ChangeExtension(path, ".old.log"), overwrite: true);
            }

            File.AppendAllText(path, text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Logging must never throw: it runs inside the crash handlers.
        }
    }
}

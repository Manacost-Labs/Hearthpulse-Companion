using System.Globalization;
using System.Text;
using Logix.Logs;

namespace Hearthpulse.Core.Data;

/// <summary>Looks through a Power log for the start times of its games, without building any of them.</summary>
internal static class PowerLogGames
{
    private const int TimeStart = 2;

    // "18:16:55" of "D 18:16:55.6237235 GameState.DebugPrintPower() - CREATE_GAME".
    private const int SecondsLength = 8;

    /// <summary>
    /// Whether a game of the log began after <paramref name="after"/>, dated as <see cref="Logix.Power.PowerParser"/> dates it.
    /// A log this reader cannot follow answers yes, which leaves it to the parser.
    /// </summary>
    public static bool AnyAfter(string powerLogPath, DateTime sessionStart, DateTime after)
    {
        var date = DateOnly.FromDateTime(sessionStart);
        var last = sessionStart.TimeOfDay;
        // Below the large object heap: this runs at every start.
        var buffer = new byte[64 * 1024];
        var held = 0;
        using var stream = new FileStream(powerLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0);
        while (true)
        {
            var read = stream.Read(buffer, held, buffer.Length - held);
            ReadOnlySpan<byte> text = buffer.AsSpan(0, held + read);
            while (text.IndexOf((byte)'\n') is >= 0 and var end)
            {
                if (IsGameAfter(text[..end], ref date, ref last, after))
                {
                    return true;
                }

                text = text[(end + 1)..];
            }

            if (read == 0)
            {
                return IsGameAfter(text, ref date, ref last, after);
            }

            if (text.Length == buffer.Length)
            {
                return true;
            }

            held = text.Length;
            text.CopyTo(buffer);
        }
    }

    private static bool IsGameAfter(ReadOnlySpan<byte> line, ref DateOnly date, ref TimeSpan last, DateTime after)
    {
        // The parser's clock runs on the GameState lines alone; the log repeats each of them as a PowerTaskList line later.
        var space = line.Length > TimeStart + SecondsLength ? line[TimeStart..].IndexOf((byte)' ') : -1;
        if (space < SecondsLength || !line[(TimeStart + space + 1)..].StartsWith("GameState."u8))
        {
            return false;
        }

        var seconds = line.Slice(TimeStart, SecondsLength);
        var time = new TimeSpan(TwoDigits(seconds), TwoDigits(seconds[3..]), TwoDigits(seconds[6..]));
        if (time < last - DecksLog.NewDayJump)
        {
            date = date.AddDays(1);
        }

        last = time;
        if (!line[(TimeStart + space + 1)..].StartsWith("GameState.DebugPrintPower() - CREATE_GAME"u8))
        {
            return false;
        }

        return !TimeOnly.TryParseExact(Encoding.ASCII.GetString(line.Slice(TimeStart, space)), "HH:mm:ss.FFFFFFF",
                   CultureInfo.InvariantCulture, DateTimeStyles.None, out var started)
               || date.ToDateTime(started) > after;
    }

    private static int TwoDigits(ReadOnlySpan<byte> text) => ((text[0] - '0') * 10) + text[1] - '0';
}

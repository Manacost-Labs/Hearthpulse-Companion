using System.Text;
using System.Text.RegularExpressions;
using Logix.Power;

namespace Hearthpulse.Tests;

/// <summary>
/// <see cref="PowerLine"/> replaced three regexes in <see cref="PowerParser"/>; it must accept exactly the same lines and
/// return the same groups. The patterns below are the ones the parser used before.
/// </summary>
public sealed class PowerLineTests
{
    private static readonly Regex Line = new(@"^[DWEI] (?<time>\d{2}:\d{2}:\d{2}\.\d+) GameState\.(?<method>DebugPrint\w+)\(\) - (?<body>.*)$");
    private static readonly Regex TagValue = new(@"^tag=(?<tag>\S+) value=(?<value>\S*)");
    private static readonly Regex TagChange = new(@"^TAG_CHANGE Entity=(?<entity>.+?) tag=(?<tag>\S+) value=(?<value>\S*)");

    private static void Same(string text)
    {
        var line = Line.Match(text);
        Assert.Equal(line.Success, PowerLine.TrySplit(text, out var time, out var method, out var body));
        if (line.Success)
        {
            Assert.Equal(line.Groups["time"].Value, text[time]);
            Assert.Equal(line.Groups["method"].Value, text[method]);
            Assert.Equal(line.Groups["body"].Value, text[body]);
        }

        var tag = TagValue.Match(text);
        Assert.Equal(tag.Success, PowerLine.TryTagValue(text, out var tagName, out var tagValue));
        if (tag.Success)
        {
            Assert.Equal(tag.Groups["tag"].Value, text[tagName]);
            Assert.Equal(tag.Groups["value"].Value, text[tagValue]);
        }

        var change = TagChange.Match(text);
        Assert.Equal(change.Success, PowerLine.TryTagChange(text, out var entity, out var changeTag, out var changeValue));
        if (change.Success)
        {
            Assert.Equal(change.Groups["entity"].Value, text[entity]);
            Assert.Equal(change.Groups["tag"].Value, text[changeTag]);
            Assert.Equal(change.Groups["value"].Value, text[changeValue]);
        }
    }

    /// <summary>Every line of a real log, and each body as the parser passes it on (trimmed).</summary>
    private static void SameForLog(IEnumerable<string> lines)
    {
        foreach (var text in lines)
        {
            Same(text);
            if (Line.Match(text) is { Success: true } m)
            {
                Same(m.Groups["body"].Value.Trim());
            }
        }
    }

    [Fact]
    public void A_real_log_splits_exactly_as_the_regexes_did() => SameForLog(BattlegroundsFixtureTests.Lines());

    [Fact]
    public void Mutated_real_lines_split_exactly_as_the_regexes_did()
    {
        var random = new Random(6);
        var lines = BattlegroundsFixtureTests.Lines().Where(l => l.Contains("GameState.", StringComparison.Ordinal)).Take(3000).ToList();
        const string Inserts = " \t\n\r=-.:()[]0123456789aZ_\u00A0\u0661\u0301";
        foreach (var line in lines)
        {
            for (var n = 0; n < 4; n++)
            {
                var text = new StringBuilder(line);
                var at = random.Next(text.Length + 1);
                switch (random.Next(3))
                {
                    case 0:
                        text.Insert(at, Inserts[random.Next(Inserts.Length)]);
                        break;
                    case 1 when at < text.Length:
                        text.Remove(at, 1);
                        break;
                    default:
                        text.Length = Math.Min(text.Length, at);
                        break;
                }

                var mutated = text.ToString();
                Same(mutated);
                if (Line.Match(mutated) is { Success: true } m)
                {
                    Same(m.Groups["body"].Value.Trim());
                }
            }
        }
    }
}

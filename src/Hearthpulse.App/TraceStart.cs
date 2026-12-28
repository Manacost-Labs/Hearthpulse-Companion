namespace Hearthpulse.App;
internal static class TraceStart
{
    static readonly List<(string, DateTime, long, long)> marks = [];
    public static void Mark(string name) => marks.Add((name, DateTime.UtcNow, GC.GetTotalAllocatedBytes(), GC.GetTotalMemory(false)));
    public static void Flush() {
        Mark("content");
        var zero = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime();
        var last=zero;
        var lines=new List<string>();
        foreach(var (name,now,alloc,mem) in marks) {
           lines.Add($"STEP {name} {(now-zero).TotalMilliseconds:F1} {(now-last).TotalMilliseconds:F1} {alloc/1024} {mem/1024}");
           last=now;
        }
        System.IO.File.WriteAllLines(System.IO.Path.Combine(Environment.GetEnvironmentVariable("HEARTHPULSE_DATA")!, "trace"),lines);
    }
}

using Hearthpulse.Core;

namespace Hearthpulse.Tests;

public sealed class CacheCleanupTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 10, 23, 20, 0, 0, DateTimeKind.Utc);
    private readonly string _cache = Path.Combine(Path.GetTempPath(), $"hp-cache-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_cache))
        {
            Directory.Delete(_cache, recursive: true);
        }
    }

    private string Write(string relative, int bytes, DateTime written)
    {
        var path = Path.Combine(_cache, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        File.SetLastWriteTimeUtc(path, written);
        return path;
    }

    /// <summary>A file of <paramref name="megabytes"/> that takes no space on the disk worth mentioning to write.</summary>
    private string WriteBig(string relative, double megabytes, DateTime written, DateTime? read = null)
    {
        var path = Write(relative, 0, written);
        using (var file = File.OpenWrite(path))
        {
            file.SetLength((long)(megabytes * 1024 * 1024));
        }

        File.SetLastWriteTimeUtc(path, written);
        File.SetLastAccessTimeUtc(path, read ?? written);
        return path;
    }

    private static void AssertKept(params string[] files) => Assert.All(files, f => Assert.True(File.Exists(f), f));

    private static void AssertGone(params string[] files) => Assert.All(files, f => Assert.False(File.Exists(f), f));

    [Fact]
    public void Removes_the_old_meta_cache_and_orphaned_temp_files()
    {
        var keep = new[]
        {
            Write("cards.ruRU.json", 100, Now.AddDays(-1)),
            Write(Path.Combine("api", "bg-heroes-top_50_percent.json"), 100, Now.AddDays(-1)),
            Write(Path.Combine("api", "card-pool.json.0123.tmp"), 10, Now.AddMinutes(-5)), // a write in progress
        };
        var meta = Write(Path.Combine("meta", "comp-stats.json"), 1000, Now.AddDays(-3));
        Write(Path.Combine("meta", "cards-50.json.abc.tmp"), 500, Now.AddDays(-3));
        var orphan = Write(Path.Combine("api", "archetype-56-mulligan.json.0f0f.tmp"), 50, Now.AddHours(-2));

        var result = CacheCleanup.Run(_cache, Now);

        AssertKept(keep);
        Assert.False(Directory.Exists(Path.GetDirectoryName(meta)));
        AssertGone(orphan);
        Assert.Equal(new CacheCleanup.Result(3, 1000 + 500 + 50), result);

        // Nothing more to do on the next start.
        Assert.Equal(new CacheCleanup.Result(0, 0), CacheCleanup.Run(_cache, Now));
    }

    [Fact]
    public void Images_stay_within_their_budgets_and_the_least_recently_used_go_first()
    {
        // Browsers' renders: 2 x 60 MB is over the 100 MB; the one read yesterday stays although it was downloaded first.
        var usedPool = WriteBig(Path.Combine("images", "manacost", "pool", "a.webp"), 60, Now.AddDays(-50), read: Now.AddDays(-1));
        var idlePool = WriteBig(Path.Combine("images", "render-ruRU", "b.png"), 60, Now.AddDays(-10));
        // The rest of the art has a budget of its own.
        var tile = WriteBig(Path.Combine("images", "tile", "c.png"), 70, Now.AddDays(-2));
        var oldCard = WriteBig(Path.Combine("images", "card", "ruRU", "d.png"), 70, Now.AddDays(-90));

        var result = CacheCleanup.Run(_cache, Now);

        AssertKept(usedPool, tile);
        AssertGone(idlePool, oldCard);
        Assert.Equal(new CacheCleanup.Result(2, 130 * 1024 * 1024), result);
    }

    [Fact]
    public void Small_images_are_kept_however_many_and_old_they_are()
    {
        var pool = Enumerable.Range(0, 2100).Select(i => Write(Path.Combine("images", "manacost", "pool", $"{i}.webp"), 1, Now.AddDays(-100))).ToArray();

        Assert.Equal(0, CacheCleanup.Run(_cache, Now).Files);
        AssertKept(pool);
    }

    [Fact]
    public void Originals_an_earlier_version_kept_as_portraits_go()
    {
        var original = WriteBig(Path.Combine("images", "manacost", "portrait", "a.jpg"), 2, Now.AddDays(-1));
        var small = WriteBig(Path.Combine("images", "manacost", "portrait", "b.jpg"), 0.05, Now.AddDays(-1));

        CacheCleanup.Run(_cache, Now);

        AssertGone(original);
        AssertKept(small);
    }

    [Fact]
    public void Answers_nobody_asks_for_any_more_go_while_the_others_are_renewed()
    {
        var used = Write(Path.Combine("api", "bg-heroes-top_50_percent.json"), 100, Now.AddHours(-5));
        var lastWeek = Write(Path.Combine("pool", "own-constructed-mulligan-0.json"), 100, Now.AddDays(-8));
        var unused = Write(Path.Combine("api", "hsguru-matchups-wild-patch_36.0.json"), 100, Now.AddDays(-31));
        var cards = Write("cards.ruRU.json.gz", 100, Now.AddHours(-5));
        var otherLanguage = Write("cards.deDE.json", 100, Now.AddDays(-40));
        // The only list of its kind, not renewed: its server may be the one that does not answer.
        var names = Write("card-names.enUS.json.gz", 100, Now.AddDays(-40));

        CacheCleanup.Run(_cache, Now);

        AssertKept(used, lastWeek, cards, names);
        AssertGone(unused, otherLanguage);
    }

    [Fact]
    public void Without_a_connection_old_answers_stay()
    {
        var files = new[]
        {
            Write(Path.Combine("api", "bg-heroes-top_50_percent.json"), 100, Now.AddDays(-40)),
            Write(Path.Combine("api", "card-pool.json"), 100, Now.AddDays(-90)),
            Write("cards.ruRU.json", 100, Now.AddDays(-40)),
        };

        Assert.Equal(0, CacheCleanup.Run(_cache, Now).Files);
        AssertKept(files);
    }

    [Fact]
    public void Answers_have_a_budget()
    {
        var fresh = WriteBig(Path.Combine("api", "a.json"), 30, Now.AddHours(-1));
        var older = WriteBig(Path.Combine("pool", "b.json"), 30, Now.AddDays(-3));

        CacheCleanup.Run(_cache, Now);

        AssertKept(fresh);
        AssertGone(older);
    }

    [Fact]
    public void A_web_profile_that_outgrew_its_limit_goes_as_a_whole()
    {
        var small = WriteBig(Path.Combine("webview2", "EBWebView", "Default", "Cache", "data_1"), 10, Now.AddDays(-1));
        var temp = Write(Path.Combine("webview2", "EBWebView", "x.tmp"), 10, Now.AddDays(-9));
        Assert.Equal(0, CacheCleanup.Run(_cache, Now).Files);
        AssertKept(small, temp);

        WriteBig(Path.Combine("webview2", "EBWebView", "Default", "Cache", "f_000001"), 30, Now.AddDays(-1));
        Write(Path.Combine("webview2.0123.old", "EBWebView", "left"), 10, Now.AddDays(-9)); // a start cut short

        Assert.Equal(4, CacheCleanup.Run(_cache, Now).Files);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_cache));
    }

    [Fact]
    public void A_web_profile_in_use_is_left_alone()
    {
        if (!OperatingSystem.IsWindows())
        {
            return; // The web view of WebView2 exists on Windows only, and elsewhere an open file does not hold its folder.
        }

        var open = WriteBig(Path.Combine("webview2", "EBWebView", "lockfile"), 40, Now.AddDays(-1));
        using (new FileStream(open, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(0, CacheCleanup.Run(_cache, Now).Files);
        }

        AssertKept(open);
    }

    [Fact]
    public void A_missing_cache_folder_is_fine()
    {
        Assert.Equal(new CacheCleanup.Result(0, 0), CacheCleanup.Run(Path.Combine(_cache, "missing"), Now));
        Directory.CreateDirectory(_cache);
    }

    [Fact]
    public void Removes_share_copies_after_a_day_and_the_work_folders_of_a_broken_log_import()
    {
        var oldShare = Write(Path.Combine("share", "aaaa", "hearthpulse-replay-20261020-ranked.hpr"), 100, Now.AddDays(-2));
        var newShare = Write(Path.Combine("share", "bbbb", "hearthpulse-replay-20261023-ranked.hpr"), 100, Now.AddHours(-2));
        var oldImport = Write(Path.Combine("import", "cccc", "20261020120000-0123456789ab.hpr"), 100, Now.AddHours(-3));
        var newImport = Write(Path.Combine("import", "dddd", "20261023195500-0123456789ab.hpr"), 100, Now.AddMinutes(-5));
        foreach (var (file, created) in new[] { (oldShare, Now.AddDays(-2)), (newShare, Now.AddHours(-2)), (oldImport, Now.AddHours(-3)), (newImport, Now.AddMinutes(-5)) })
        {
            Directory.SetCreationTimeUtc(Path.GetDirectoryName(file)!, created);
        }

        CacheCleanup.Run(_cache, Now);

        Assert.False(Directory.Exists(Path.GetDirectoryName(oldShare)));
        Assert.False(Directory.Exists(Path.GetDirectoryName(oldImport)));
        Assert.True(File.Exists(newShare));
        Assert.True(File.Exists(newImport));
    }
}

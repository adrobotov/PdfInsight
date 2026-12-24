using PdfInsight.Core.Cache;

namespace PdfInsight.Tests;

/// <summary>File-backed parse cache: key naming, round-trip and failure tolerance.</summary>
public class FileParseCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"pdfinsight-cache-{Guid.NewGuid():N}");

    private static ParseCacheKey Key(string path = "/docs/a.pdf", string mode = "fast", string? pages = null, long size = 100) =>
        new(path, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), size, mode, pages);

    [Fact]
    public async Task Read_of_missing_entry_returns_null()
    {
        var cache = new FileParseCache(_root);

        var result = await cache.TryReadAsync(Key());

        Assert.Null(result);
    }

    [Fact]
    public async Task Write_then_read_round_trips_the_payload()
    {
        var cache = new FileParseCache(_root);
        var key = Key();

        await cache.WriteAsync(key, "{\"hello\":\"world\"}");

        var result = await cache.TryReadAsync(key);
        Assert.Equal("{\"hello\":\"world\"}", result);
    }

    [Fact]
    public async Task Different_modes_produce_different_cache_files()
    {
        var cache = new FileParseCache(_root);

        await cache.WriteAsync(Key(mode: "fast"), "fast-body");
        await cache.WriteAsync(Key(mode: "hybrid"), "hybrid-body");

        Assert.Equal("fast-body", await cache.TryReadAsync(Key(mode: "fast")));
        Assert.Equal("hybrid-body", await cache.TryReadAsync(Key(mode: "hybrid")));
    }

    [Fact]
    public async Task Different_page_filters_are_cached_separately()
    {
        var cache = new FileParseCache(_root);

        await cache.WriteAsync(Key(pages: null), "all-body");
        await cache.WriteAsync(Key(pages: "1-3"), "range-body");

        Assert.Equal("all-body", await cache.TryReadAsync(Key(pages: null)));
        Assert.Equal("range-body", await cache.TryReadAsync(Key(pages: "1-3")));
    }

    [Fact]
    public void Cache_key_is_stable_and_encodes_identity()
    {
        var a = Key(path: "/docs/a.pdf", mode: "fast", size: 100);
        var same = Key(path: "/docs/a.pdf", mode: "fast", size: 100);
        var other = Key(path: "/docs/b.pdf", mode: "fast", size: 100);

        Assert.Equal(a.FileName, same.FileName);
        Assert.NotEqual(a.FileName, other.FileName);
        Assert.NotEqual(a.PathHash, other.PathHash);
    }

    [Fact]
    public void Pages_hash_distinguishes_null_from_all()
    {
        Assert.Equal("all", Key(pages: null).PagesHash);
        Assert.NotEqual("all", Key(pages: "1-3").PagesHash);
    }

    [Fact]
    public async Task Write_leaves_no_temporary_files()
    {
        var cache = new FileParseCache(_root);

        await cache.WriteAsync(Key(), "payload");

        var files = Directory.GetFiles(_root);
        Assert.Single(files);
        Assert.EndsWith(".json", files[0]);
    }

    [Fact]
    public async Task Expired_entries_are_evicted_on_write()
    {
        var cache = new FileParseCache(new CacheOptions { Directory = _root, TtlHours = 1, MaxSizeMb = 0 });
        var oldKey = Key(path: "/docs/old.pdf");
        await cache.WriteAsync(oldKey, "old");

        var oldFile = Path.Combine(_root, oldKey.FileName);
        File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddHours(-2));

        var newKey = Key(path: "/docs/new.pdf");
        await cache.WriteAsync(newKey, "new");

        Assert.Null(await cache.TryReadAsync(oldKey));
        Assert.Equal("new", await cache.TryReadAsync(newKey));
    }

    [Fact]
    public async Task Expired_entry_is_not_returned_on_read_even_without_a_write()
    {
        var cache = new FileParseCache(new CacheOptions { Directory = _root, TtlHours = 1, MaxSizeMb = 0 });
        var key = Key(path: "/docs/stale.pdf");
        await cache.WriteAsync(key, "stale-body");

        var cacheFile = Path.Combine(_root, key.FileName);
        File.SetLastWriteTimeUtc(cacheFile, DateTime.UtcNow.AddHours(-2));

        Assert.Null(await cache.TryReadAsync(key));
        Assert.False(File.Exists(cacheFile));
    }

    [Fact]
    public async Task Fresh_entry_is_returned_on_read()
    {
        var cache = new FileParseCache(new CacheOptions { Directory = _root, TtlHours = 1, MaxSizeMb = 0 });
        var key = Key(path: "/docs/fresh.pdf");
        await cache.WriteAsync(key, "fresh-body");

        Assert.Equal("fresh-body", await cache.TryReadAsync(key));
    }

    [Fact]
    public async Task Oversized_cache_evicts_the_oldest_entry()
    {
        var cache = new FileParseCache(new CacheOptions { Directory = _root, MaxSizeMb = 1, TtlHours = 0 });
        var firstKey = Key(path: "/docs/first.pdf");
        await cache.WriteAsync(firstKey, new string('a', 600 * 1024));
        File.SetLastWriteTimeUtc(Path.Combine(_root, firstKey.FileName), DateTime.UtcNow.AddMinutes(-10));

        var secondKey = Key(path: "/docs/second.pdf");
        await cache.WriteAsync(secondKey, new string('b', 600 * 1024));

        Assert.Null(await cache.TryReadAsync(firstKey));
        Assert.Equal(600 * 1024, (await cache.TryReadAsync(secondKey))?.Length);
    }

    [Fact]
    public void Variant_is_part_of_the_cache_file_name()
    {
        var plain = Key(pages: "1-3");
        var variant = plain with { Variant = "dpi:150" };

        Assert.NotEqual(plain.FileName, variant.FileName);
        Assert.NotNull(plain.FileName);
    }

    [Fact]
    public void Schema_version_is_part_of_the_cache_file_name()
    {
        var key = Key();

        // The schema version must appear in the file name so that bumping it
        // invalidates all old entries automatically.
        Assert.Contains(ParseCacheKey.SchemaVersion, key.FileName);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup.
        }
    }
}

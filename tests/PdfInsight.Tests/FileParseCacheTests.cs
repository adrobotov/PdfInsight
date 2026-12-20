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

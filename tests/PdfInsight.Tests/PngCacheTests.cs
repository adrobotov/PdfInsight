using PdfInsight.Core.Cache;
using PdfInsight.Core.Rendering;

namespace PdfInsight.Tests;

/// <summary>
/// CORE-17: the PNG cache reuses rendered pages between diff/hybrid calls, enforces
/// TTL and size limits, and degrades to a miss when the entry is missing or expired.
/// </summary>
public class PngCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"pdfinsight-png-{Guid.NewGuid():N}");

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

    [Fact]
    public async Task Get_or_add_renders_once_and_reuses_the_cached_png()
    {
        var cache = new PngCache(_root);
        var calls = 0;
        async Task<byte[]> Factory(CancellationToken _)
        {
            calls++;
            await Task.Delay(1);
            return [1, 2, 3, 4];
        }

        var first = await cache.GetOrAddAsync("page-1", Factory);
        var second = await cache.GetOrAddAsync("page-1", Factory);

        Assert.Equal(1, calls);
        Assert.Equal([1, 2, 3, 4], first);
        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Missing_key_is_a_miss()
    {
        var cache = new PngCache(_root);

        Assert.Null(await cache.TryGetAsync("absent"));
    }

    [Fact]
    public async Task Expired_entry_is_not_returned()
    {
        var cache = new PngCache(new CacheOptions { Directory = _root, TtlHours = 1 });
        await cache.WriteAsync("page-1", [9, 9, 9]);

        var files = Directory.GetFiles(Path.Combine(_root, "png"), "*.png");
        var file = Assert.Single(files);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddHours(-2));

        Assert.Null(await cache.TryGetAsync("page-1"));
    }

    [Fact]
    public async Task Size_limit_evicts_the_oldest_entries()
    {
        // MaxSizeMb is whole megabytes; 1 MB with ~600 KB entries keeps only the newest.
        var cache = new PngCache(new CacheOptions { Directory = _root, MaxSizeMb = 1, TtlHours = 0 });
        var payload = new byte[600 * 1024];

        await cache.WriteAsync("old", payload);
        var oldFile = Directory.GetFiles(Path.Combine(_root, "png"), "*.png").Single();
        File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddMinutes(-5));

        await cache.WriteAsync("new", payload);

        Assert.Null(await cache.TryGetAsync("old"));
        Assert.NotNull(await cache.TryGetAsync("new"));
    }
}
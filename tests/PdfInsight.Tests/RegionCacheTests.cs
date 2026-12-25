using PdfInsight.Core.Cache;
using Xunit;

namespace PdfInsight.Tests;

/// <summary>
/// Tests for region-level caching (stage 10.4).
/// </summary>
public class RegionCacheTests
{
    private static RegionCacheKey CreateKey(
        string filePath = "/test.pdf",
        DateTimeOffset? fileMtime = null,
        long fileSize = 1024,
        int pageNumber = 1,
        double[]? bbox = null,
        int dpi = 150,
        string? instruction = null,
        string? variant = null)
    {
        return new RegionCacheKey(
            filePath,
            fileMtime ?? DateTimeOffset.UtcNow,
            fileSize,
            pageNumber,
            bbox,
            dpi,
            instruction,
            variant);
    }

    [Fact]
    public void RegionCacheKey_DifferentKeys_DifferentStrings()
    {
        var key1 = CreateKey(bbox: new double[] { 0, 0, 100, 100 });
        var key2 = CreateKey(bbox: new double[] { 100, 100, 200, 200 });

        var keyStr1 = key1.ToKeyString();
        var keyStr2 = key2.ToKeyString();

        Assert.NotEqual(keyStr1, keyStr2);
    }

    [Fact]
    public void RegionCacheKey_SameKey_SameString()
    {
        var mtime = DateTimeOffset.UtcNow;
        var bbox = new double[] { 0, 0, 100, 100 };

        var key1 = CreateKey(bbox: bbox, fileMtime: mtime);
        var key2 = CreateKey(bbox: bbox, fileMtime: mtime);

        Assert.Equal(key1.ToKeyString(), key2.ToKeyString());
    }

    [Fact]
    public async Task InMemoryRegionCache_WriteAndRead_ReturnsContent()
    {
        var cache = new InMemoryRegionCache(ttlHours: 1);
        var key = CreateKey();

        await cache.WriteAsync(key, "test content");
        var result = await cache.TryReadAsync(key);

        Assert.Equal("test content", result);
    }

    [Fact]
    public async Task InMemoryRegionCache_ReadMissing_ReturnsNull()
    {
        var cache = new InMemoryRegionCache();
        var key = CreateKey();

        var result = await cache.TryReadAsync(key);

        Assert.Null(result);
    }

    [Fact]
    public async Task InMemoryRegionCache_TtlExpiry_ReturnsNull()
    {
        var cache = new InMemoryRegionCache(ttlHours: 0); // Instant expiry
        var key = CreateKey();

        await cache.WriteAsync(key, "test content");
        var result = await cache.TryReadAsync(key);

        Assert.Null(result);
    }

    [Fact]
    public async Task InMemoryRegionCache_Cleanup_RemovesExpired()
    {
        var cache = new InMemoryRegionCache(ttlHours: 0); // Instant expiry

        await cache.WriteAsync(CreateKey(), "content1");
        await cache.WriteAsync(CreateKey(), "content2");

        await cache.CleanupAsync();

        // After cleanup, entries should be removed
        Assert.Null(await cache.TryReadAsync(CreateKey()));
    }

    [Fact]
    public async Task InMemoryRegionCache_ThreadSafety_ConcurrentOperations()
    {
        var cache = new InMemoryRegionCache();
        var tasks = new List<Task>();

        // Write and read concurrently
        for (var i = 0; i < 10; i++)
        {
            var key = CreateKey(bbox: new double[] { i, i, i + 10, i + 10 });

            tasks.Add(Task.Run(async () =>
            {
                await cache.WriteAsync(key, $"content-{i}");
                var result = await cache.TryReadAsync(key);
                Assert.Equal($"content-{i}", result);
            }));
        }

        await Task.WhenAll(tasks);
    }
}
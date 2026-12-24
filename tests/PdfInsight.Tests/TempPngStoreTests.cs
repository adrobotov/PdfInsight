using PdfInsight.Core.Pipeline;
using PdfInsight.Core.Rendering;

namespace PdfInsight.Tests;

/// <summary>
/// CORE-17: the region PNG temp directory is bounded by file count, total size and
/// TTL; the newest file (the one just written) always survives so its path stays valid.
/// </summary>
public class TempPngStoreTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), $"pdfinsight-temp-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup.
        }
    }

    private TempPngStore Store(int maxFiles = 200, long maxTotalMb = 256, int ttlHours = 24) =>
        new(new RenderingOptions
        {
            TempDirectory = _tempRoot,
            TempPngMaxFiles = maxFiles,
            TempPngMaxTotalMb = maxTotalMb,
            TempPngTtlHours = ttlHours,
        });

    [Fact]
    public async Task File_count_limit_is_enforced_by_evicting_the_oldest()
    {
        var store = Store(maxFiles: 3);
        var paths = new List<string>();
        for (var i = 0; i < 6; i++)
        {
            var path = await store.SaveAsync([1, 2, 3], CancellationToken.None);
            Assert.NotNull(path);
            paths.Add(path!);
            // Distinct timestamps make the eviction order deterministic.
            File.SetLastWriteTimeUtc(path!, DateTime.UtcNow.AddMinutes(-(6 - i)));
        }

        var files = Directory.GetFiles(store.Directory, "region-*.png");
        Assert.Equal(3, files.Length);
        Assert.Contains(paths[5], files);
        Assert.DoesNotContain(paths[0], files);
        Assert.DoesNotContain(paths[1], files);
        Assert.DoesNotContain(paths[2], files);
    }

    [Fact]
    public async Task Total_size_limit_is_enforced_by_evicting_the_oldest()
    {
        // 1 MB cap; each PNG is ~600 KB, so only one can survive.
        var store = Store(maxFiles: 100, maxTotalMb: 1);
        var payload = new byte[600 * 1024];
        var paths = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var path = await store.SaveAsync(payload, CancellationToken.None);
            Assert.NotNull(path);
            paths.Add(path!);
            File.SetLastWriteTimeUtc(path!, DateTime.UtcNow.AddMinutes(-(3 - i)));
        }

        var files = Directory.GetFiles(store.Directory, "region-*.png");
        Assert.Single(files);
        Assert.Equal(paths[2], files[0]);
        Assert.True(new FileInfo(files[0]).Length <= 1024 * 1024);
    }

    [Fact]
    public async Task Expired_files_are_pruned_by_ttl()
    {
        var store = Store(maxFiles: 100, ttlHours: 1);
        var old = await store.SaveAsync([1], CancellationToken.None);
        Assert.NotNull(old);
        File.SetLastWriteTimeUtc(old!, DateTime.UtcNow.AddHours(-2));

        var fresh = await store.SaveAsync([2], CancellationToken.None);
        Assert.NotNull(fresh);

        var files = Directory.GetFiles(store.Directory, "region-*.png");
        Assert.Single(files);
        Assert.Equal(fresh, files[0]);
    }
}
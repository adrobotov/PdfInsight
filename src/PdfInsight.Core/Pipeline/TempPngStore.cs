using PdfInsight.Core.Rendering;

namespace PdfInsight.Core.Pipeline;

/// <summary>
/// Saves rendered region PNGs to a bounded temp directory. The files are handed
/// back to the client but remain disposable: entries older than the TTL are pruned,
/// and the directory is kept under both a file-count and a total-size cap (CORE-17)
/// by evicting the oldest files first.
/// </summary>
public sealed class TempPngStore
{
    private readonly string _directory;
    private readonly int _maxFiles;
    private readonly long _maxTotalBytes;
    private readonly TimeSpan _ttl;

    public TempPngStore(RenderingOptions options)
    {
        var root = options.TempDirectory ?? Path.GetTempPath();
        _directory = Path.Combine(root, "pdfinsight-regions");
        _maxFiles = Math.Max(1, options.TempPngMaxFiles);
        _maxTotalBytes = options.TempPngMaxTotalMb <= 0 ? 0 : options.TempPngMaxTotalMb * 1024 * 1024;
        _ttl = options.TempPngTtlHours <= 0 ? TimeSpan.Zero : TimeSpan.FromHours(options.TempPngTtlHours);
    }

    /// <summary>The directory the region PNGs are written to.</summary>
    public string Directory => _directory;

    /// <summary>Writes the PNG and returns its path, or null when the write failed.</summary>
    public async Task<string?> SaveAsync(byte[] png, CancellationToken cancellationToken)
    {
        try
        {
            System.IO.Directory.CreateDirectory(_directory);

            var file = Path.Combine(_directory, $"region-{Guid.NewGuid():N}.png");
            await File.WriteAllBytesAsync(file, png, cancellationToken);
            EnforceLimits(file);
            return file;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void EnforceLimits(string newestFile)
    {
        var entries = new DirectoryInfo(_directory)
            .EnumerateFiles("region-*.png")
            .Select(file => new Entry(file, file.LastWriteTimeUtc, file.Length))
            .OrderBy(entry => entry.LastWriteUtc)
            .ThenBy(entry => entry.File.Name, StringComparer.Ordinal)
            .ToList();

        var now = DateTime.UtcNow;

        // 1. TTL: anything older than the allowed age goes first.
        if (_ttl > TimeSpan.Zero)
        {
            entries.RemoveAll(entry =>
            {
                if (now - entry.LastWriteUtc <= _ttl)
                {
                    return false;
                }

                TryDeleteFile(entry.File);
                return true;
            });
        }

        // 2. Count limit: keep at most _maxFiles newest files.
        while (entries.Count > _maxFiles)
        {
            if (!RemoveOldest(entries, newestFile))
            {
                break;
            }
        }

        // 3. Size limit: drop the oldest files until the total fits.
        if (_maxTotalBytes > 0)
        {
            var total = entries.Sum(entry => entry.Size);
            while (total > _maxTotalBytes && entries.Count > 0)
            {
                if (!RemoveOldest(entries, newestFile))
                {
                    break;
                }

                total = entries.Sum(entry => entry.Size);
            }
        }
    }

    /// <summary>
    /// Evicts the oldest entry other than <paramref name="protectedFile"/> (the PNG
    /// just written must survive so the caller can return its path).
    /// </summary>
    private static bool RemoveOldest(List<Entry> entries, string protectedFile)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].File.FullName.Equals(protectedFile, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            TryDeleteFile(entries[i].File);
            entries.RemoveAt(i);
            return true;
        }

        return false;
    }

    private static void TryDeleteFile(FileInfo file)
    {
        try
        {
            file.Delete();
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private readonly record struct Entry(FileInfo File, DateTime LastWriteUtc, long Size);
}

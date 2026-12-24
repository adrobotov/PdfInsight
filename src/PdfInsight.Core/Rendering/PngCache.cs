using System.Security.Cryptography;
using System.Text;
using PdfInsight.Core.Cache;

namespace PdfInsight.Core.Rendering;

/// <summary>
/// On-disk cache for rendered page PNGs (CORE-17): diff_engines and hybrid repair
/// render the same pages repeatedly, so the rasterised image is reused instead of
/// spawning pdftoppm again. Entries are keyed by a hash of the caller key and
/// bounded by the shared cache options (TTL and total size).
/// </summary>
public sealed class PngCache
{
    private readonly string _root;
    private readonly long _maxSizeBytes;
    private readonly TimeSpan _ttl;

    public PngCache(string? rootDirectory = null)
        : this(new CacheOptions { Directory = rootDirectory })
    {
    }

    public PngCache(CacheOptions options)
    {
        var baseDirectory = options.Directory
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PdfInsight",
                "cache");
        _root = Path.Combine(baseDirectory, "png");
        _maxSizeBytes = options.MaxSizeMb <= 0 ? 0 : options.MaxSizeMb * 1024 * 1024;
        _ttl = options.TtlHours <= 0 ? TimeSpan.Zero : TimeSpan.FromHours(options.TtlHours);
    }

    /// <summary>Returns the cached PNG for <paramref name="key"/>, or null on a miss.</summary>
    public async Task<byte[]?> TryGetAsync(string key, CancellationToken cancellationToken = default)
    {
        var path = FilePath(key);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            // TTL must be enforced on read as well: an untouched cache directory
            // would otherwise keep stale images past their expiry.
            if (_ttl > TimeSpan.Zero && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > _ttl)
            {
                TryDelete(path);
                return null;
            }

            return await File.ReadAllBytesAsync(path, cancellationToken);
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Stores a PNG under <paramref name="key"/> (best effort).</summary>
    public async Task WriteAsync(string key, byte[] png, CancellationToken cancellationToken = default)
    {
        var target = FilePath(key);
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(_root);
            await File.WriteAllBytesAsync(temp, png, cancellationToken);
            File.Move(temp, target, overwrite: true);
            Evict();
        }
        catch (IOException)
        {
            // The PNG cache is an optimisation: a failed write must not fail the request.
        }
        catch (UnauthorizedAccessException)
        {
        }
        finally
        {
            TryDelete(temp);
        }
    }

    /// <summary>Returns the cached PNG or renders it through <paramref name="factory"/> and caches it.</summary>
    public async Task<byte[]> GetOrAddAsync(
        string key,
        Func<CancellationToken, Task<byte[]>> factory,
        CancellationToken cancellationToken = default)
    {
        var cached = await TryGetAsync(key, cancellationToken);
        if (cached is not null)
        {
            return cached;
        }

        var png = await factory(cancellationToken);
        await WriteAsync(key, png, cancellationToken);
        return png;
    }

    private string FilePath(string key)
    {
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
        return Path.Combine(_root, hash + ".png");
    }

    private void Evict()
    {
        try
        {
            var entries = new DirectoryInfo(_root)
                .EnumerateFiles("*.png")
                .Select(file => new CacheEntry(file, file.LastWriteTimeUtc, file.Length))
                .ToList();

            var now = DateTime.UtcNow;
            foreach (var entry in entries)
            {
                if (_ttl > TimeSpan.Zero && now - entry.LastWriteUtc > _ttl)
                {
                    TryDelete(entry.File);
                }
            }

            if (_maxSizeBytes > 0)
            {
                var total = entries.Where(entry => entry.File.Exists).Sum(entry => entry.Size);
                if (total > _maxSizeBytes)
                {
                    foreach (var entry in entries.OrderBy(entry => entry.LastWriteUtc))
                    {
                        if (total <= _maxSizeBytes)
                        {
                            break;
                        }

                        TryDelete(entry.File);
                        total -= entry.Size;
                    }
                }
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDelete(FileInfo file)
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

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private readonly record struct CacheEntry(FileInfo File, DateTime LastWriteUtc, long Size);
}
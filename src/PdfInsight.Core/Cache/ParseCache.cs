using System.Security.Cryptography;

namespace PdfInsight.Core.Cache;

/// <summary>Configuration for the on-disk parse cache.</summary>
public sealed class CacheOptions
{
    /// <summary>Cache directory; <c>null</c> = <c>%LocalAppData%/PdfInsight/cache</c>.</summary>
    public string? Directory { get; set; }

    /// <summary>Maximum total cache size in megabytes; 0 disables the limit.</summary>
    public long MaxSizeMb { get; set; } = 512;

    /// <summary>Cache entry time-to-live in hours; 0 disables expiry.</summary>
    public int TtlHours { get; set; } = 168;
}

/// <summary>
/// Cache key for one parse result. Identity is path + mtime + size (cheap
/// invalidation, no content hashing on every call); the parse mode AND page filter
/// are part of the key because fast/hybrid results differ and page subsets should be cached separately.
/// </summary>
public sealed record ParseCacheKey(string Path, DateTimeOffset Mtime, long Size, string Mode, string? Pages, string? Variant = null)
{
    /// <summary>
    /// Version of the parse schema. Bump this whenever the parse output changes in a way
    /// that makes old cached entries stale (new fields, changed scoring, fixed bugs).
    /// </summary>
    public const string SchemaVersion = "v2";

    public string FileName => $"{SchemaVersion}-{PathHash}-{Mode}-{PagesHash}{VariantPart}-{Size}-{Mtime.ToUnixTimeSeconds()}.json";

    public string PathHash => Convert.ToHexString(SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(Path)))
        .ToLowerInvariant()[..16];

    public string PagesHash => Pages is null 
        ? "all" 
        : Convert.ToHexString(SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(Pages)))
            .ToLowerInvariant()[..16];

    private string VariantPart => Variant is null
        ? string.Empty
        : "-" + Convert.ToHexString(SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(Variant)))
            .ToLowerInvariant()[..16];
}

/// <summary>Very small parse-result cache; swap for SQLite when paging/reporting is needed.</summary>
public interface IParseCache
{
    Task<string?> TryReadAsync(ParseCacheKey key, CancellationToken cancellationToken = default);
    Task WriteAsync(ParseCacheKey key, string payload, CancellationToken cancellationToken = default);
}

/// <summary>Stores cached JSON payloads as files under a cache directory.</summary>
public sealed class FileParseCache : IParseCache
{
    private readonly string _root;
    private readonly long _maxSizeBytes;
    private readonly TimeSpan _ttl;

    public FileParseCache(string? rootDirectory = null)
        : this(new CacheOptions { Directory = rootDirectory })
    {
    }

    public FileParseCache(CacheOptions options)
    {
        _root = options.Directory
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PdfInsight",
                "cache");
        _maxSizeBytes = options.MaxSizeMb <= 0 ? 0 : options.MaxSizeMb * 1024 * 1024;
        _ttl = options.TtlHours <= 0 ? TimeSpan.Zero : TimeSpan.FromHours(options.TtlHours);
    }

    public async Task<string?> TryReadAsync(ParseCacheKey key, CancellationToken cancellationToken = default)
    {
        var path = Path.Combine(_root, key.FileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return await File.ReadAllTextAsync(path, cancellationToken);
        }
        catch (IOException)
        {
            return null;
        }
    }

    public async Task WriteAsync(ParseCacheKey key, string payload, CancellationToken cancellationToken = default)
    {
        var target = Path.Combine(_root, key.FileName);
        // A unique temp name keeps concurrent writers for the same key from
        // colliding on a shared intermediate file.
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(_root);
            await File.WriteAllTextAsync(temp, payload, cancellationToken);
            File.Move(temp, target, overwrite: true);
            Evict();
        }
        catch (IOException)
        {
            // Cache is an optimisation: a failed write must not fail the request.
        }
        catch (UnauthorizedAccessException)
        {
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private void Evict()
    {
        try
        {
            var entries = new DirectoryInfo(_root)
                .EnumerateFiles("*.json")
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
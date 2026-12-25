using System.Security.Cryptography;
using System.Text;

namespace PdfInsight.Core.Cache;

/// <summary>
/// Cache key for a specific region (bbox) of a PDF page.
/// Enables granular caching of VLM results for specific regions.
/// </summary>
public sealed record RegionCacheKey(
    string FilePath,
    DateTimeOffset FileMtime,
    long FileSize,
    int PageNumber,
    double[]? Bbox,
    int Dpi,
    string? Instruction,
    string? Variant = null)
{
    /// <summary>Version of the cache schema.</summary>
    public const string SchemaVersion = "v1";

    /// <summary>Generates a unique cache key string.</summary>
    public string ToKeyString()
    {
        var sb = new StringBuilder();
        sb.Append(SchemaVersion);
        sb.Append('-');
        sb.Append(HashString(FilePath));
        sb.Append('-');
        sb.Append(FileMtime.ToUnixTimeSeconds());
        sb.Append('-');
        sb.Append(FileSize);
        sb.Append('-');
        sb.Append(PageNumber);
        sb.Append('-');
        
        if (Bbox is not null)
        {
            sb.Append(HashString(string.Join(",", Bbox)));
        }
        else
        {
            sb.Append("full");
        }
        
        sb.Append('-');
        sb.Append(Dpi);
        sb.Append('-');
        
        if (Instruction is not null)
        {
            sb.Append(HashString(Instruction));
        }
        else
        {
            sb.Append("default");
        }
        
        if (Variant is not null)
        {
            sb.Append('-');
            sb.Append(HashString(Variant));
        }
        
        return sb.ToString();
    }

    private static string HashString(string input)
    {
        var bytes = SHA1.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes).ToLowerInvariant()[..16];
    }
}

/// <summary>
/// Interface for region-level caching. Enables caching of individual page regions
/// rather than entire documents, reducing redundant VLM calls.
/// </summary>
public interface IRegionCache
{
    /// <summary>Attempts to read a cached region result.</summary>
    Task<string?> TryReadAsync(RegionCacheKey key, CancellationToken cancellationToken = default);

    /// <summary>Writes a region result to the cache.</summary>
    Task WriteAsync(RegionCacheKey key, string content, CancellationToken cancellationToken = default);

    /// <summary>Removes all expired entries from the cache.</summary>
    Task CleanupAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// In-memory region cache with TTL support. Suitable for single-process scenarios.
/// </summary>
public sealed class InMemoryRegionCache : IRegionCache
{
    private readonly Dictionary<string, CacheEntry> _cache = new();
    private readonly object _lock = new();
    private readonly TimeSpan _ttl;

    public InMemoryRegionCache(int ttlHours = 24)
    {
        _ttl = TimeSpan.FromHours(ttlHours);
    }

    public Task<string?> TryReadAsync(RegionCacheKey key, CancellationToken cancellationToken = default)
    {
        var keyString = key.ToKeyString();
        
        lock (_lock)
        {
            if (_cache.TryGetValue(keyString, out var entry))
            {
                if (DateTime.UtcNow - entry.CreatedAt < _ttl)
                {
                    return Task.FromResult<string?>(entry.Content);
                }
                
                // Expired, remove it
                _cache.Remove(keyString);
            }
        }
        
        return Task.FromResult<string?>(null);
    }

    public Task WriteAsync(RegionCacheKey key, string content, CancellationToken cancellationToken = default)
    {
        var keyString = key.ToKeyString();
        
        lock (_lock)
        {
            _cache[keyString] = new CacheEntry(content, DateTime.UtcNow);
        }
        
        return Task.CompletedTask;
    }

    public Task CleanupAsync(CancellationToken cancellationToken = default)
    {
        lock (_lock)
        {
            var expired = _cache
                .Where(kvp => DateTime.UtcNow - kvp.Value.CreatedAt >= _ttl)
                .Select(kvp => kvp.Key)
                .ToList();
                
            foreach (var key in expired)
            {
                _cache.Remove(key);
            }
        }
        
        return Task.CompletedTask;
    }

    private sealed record CacheEntry(string Content, DateTime CreatedAt);
}
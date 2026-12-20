using System.Security.Cryptography;

namespace PdfInsight.Core.Cache;

/// <summary>
/// Cache key for one parse result. Identity is path + mtime + size (cheap
/// invalidation, no content hashing on every call); the parse mode AND page filter
/// are part of the key because fast/hybrid results differ and page subsets should be cached separately.
/// </summary>
public sealed record ParseCacheKey(string Path, DateTimeOffset Mtime, long Size, string Mode, string? Pages)
{
    public string FileName => $"{PathHash}-{Mode}-{PagesHash}-{Size}-{Mtime.ToUnixTimeSeconds()}.json";

    public string PathHash => Convert.ToHexString(SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(Path)))
        .ToLowerInvariant()[..16];

    public string PagesHash => Pages is null 
        ? "all" 
        : Convert.ToHexString(SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(Pages)))
            .ToLowerInvariant()[..16];
}

/// <summary>Very small parse-result cache; swap for SQLite when paging/reporting is needed.</summary>
public interface IParseCache
{
    Task<string?> TryReadAsync(ParseCacheKey key, CancellationToken cancellationToken = default);
    Task WriteAsync(ParseCacheKey key, string payload, CancellationToken cancellationToken = default);
}

/// <summary>Stores cached JSON payloads as files under a cache directory.</summary>
public sealed class FileParseCache(string? rootDirectory = null) : IParseCache
{
    private readonly string _root = rootDirectory
        ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PdfInsight",
            "cache");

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
        try
        {
            Directory.CreateDirectory(_root);
            var path = Path.Combine(_root, key.FileName);
            var temp = path + ".tmp";
            await File.WriteAllTextAsync(temp, payload, cancellationToken);
            File.Move(temp, path, overwrite: true);
        }
        catch (IOException)
        {
            // Cache is an optimisation: a failed write must not fail the request.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
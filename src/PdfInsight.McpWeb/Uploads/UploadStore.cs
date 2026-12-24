using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace PdfInsight.McpWeb.Uploads;

/// <summary>
/// WEB-7: temporary store for PDFs uploaded over HTTP. Files are kept in a
/// process-scoped directory, bounded by a total size and a TTL, and can be
/// referenced by the parse_pdf tool through the returned path.
/// </summary>
public sealed class UploadStore
{
    private readonly string _root;
    private readonly long _maxTotalBytes;
    private readonly TimeSpan _ttl;

    public UploadStore(IOptions<UploadOptions> options)
    {
        var value = options.Value;
        _root = value.Directory
            ?? Path.Combine(Path.GetTempPath(), $"pdfinsight-uploads-{Guid.NewGuid():N}");
        _maxTotalBytes = value.MaxTotalSizeMb <= 0 ? 0 : value.MaxTotalSizeMb * 1024L * 1024L;
        _ttl = value.TtlHours <= 0 ? TimeSpan.Zero : TimeSpan.FromHours(value.TtlHours);
    }

    /// <summary>
    /// Stores an uploaded PDF and returns its id and filesystem path. Throws
    /// <see cref="UploadTooLargeException"/> when the payload exceeds the limit.
    /// </summary>
    public async Task<UploadRecord> SaveAsync(
        Stream content,
        string fileName,
        long maxFileSizeBytes,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_root);

        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName))
        {
            safeName = "upload.pdf";
        }

        var target = Path.Combine(_root, id + "-" + safeName);
        var temp = target + ".tmp";

        long size = 0;
        await using (var output = File.Create(temp))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                size += read;
                if (size > maxFileSizeBytes)
                {
                    output.Close();
                    TryDelete(temp);
                    throw new UploadTooLargeException(
                        $"Upload exceeds the {maxFileSizeBytes / (1024 * 1024)} MB limit.");
                }

                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }

        File.Move(temp, target);
        var record = new UploadRecord(id, target, size, DateTime.UtcNow);
        EnforceTotalLimit();
        return record;
    }

    /// <summary>Returns the stored path for an id, or null when unknown or expired.</summary>
    public string? GetPath(string id)
    {
        var match = Directory.EnumerateFiles(_root, id + "-*")
            .FirstOrDefault(file =>
                _ttl <= TimeSpan.Zero ||
                DateTime.UtcNow - File.GetLastWriteTimeUtc(file) <= _ttl);
        return match;
    }

    /// <summary>Removes uploads older than the configured TTL.</summary>
    public void Cleanup()
    {
        if (_ttl <= TimeSpan.Zero || !Directory.Exists(_root))
        {
            return;
        }

        var cutoff = DateTime.UtcNow - _ttl;
        foreach (var file in Directory.EnumerateFiles(_root))
        {
            if (File.GetLastWriteTimeUtc(file) < cutoff)
            {
                TryDelete(file);
            }
        }
    }

    private void EnforceTotalLimit()
    {
        if (_maxTotalBytes <= 0 || !Directory.Exists(_root))
        {
            return;
        }

        var files = Directory.EnumerateFiles(_root)
            .Select(file => new { File = file, Modified = File.GetLastWriteTimeUtc(file), Size = new FileInfo(file).Length })
            .OrderBy(item => item.Modified)
            .ToList();

        var total = files.Sum(item => item.Size);
        foreach (var item in files)
        {
            if (total <= _maxTotalBytes)
            {
                break;
            }

            TryDelete(item.File);
            total -= item.Size;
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
}

/// <summary>Raised when an uploaded PDF exceeds the configured size limit.</summary>
public sealed class UploadTooLargeException(string message) : Exception(message);

/// <summary>A stored upload: id, path, size and creation time.</summary>
public sealed record UploadRecord(string Id, string Path, long Size, DateTime CreatedAt);
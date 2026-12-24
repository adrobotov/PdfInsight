using PdfInsight.Core.Fetch;
using PdfInsight.Core.Security;

namespace PdfInsight.McpTools;

/// <summary>
/// Turns the 'path'/'url' pair of a tool call into a local PDF path: either the
/// caller-supplied path, or a file downloaded from 'url' into the server-owned fetch
/// directory. Downloaded files are checked against the same file access policy as
/// local paths, so enabling FileAccess still restricts what the server will read.
/// </summary>
public sealed class PdfSourceResolver(RemoteFetchService fetcher, IFileAccessPolicy fileAccess)
{
    /// <summary>
    /// Resolves exactly one of <paramref name="path"/> or <paramref name="url"/> into a
    /// local file path.
    /// </summary>
    /// <exception cref="ArgumentException">Neither or both of the two are provided.</exception>
    /// <exception cref="UnauthorizedAccessException">
    /// The download directory is not allowed by the file access policy.
    /// </exception>
    public async Task<string> ResolveAsync(
        string? path,
        string? url,
        CancellationToken cancellationToken = default)
    {
        var normalizedPath = string.IsNullOrWhiteSpace(path) ? null : NormalizePath(path);
        var normalizedUrl = string.IsNullOrWhiteSpace(url) ? null : url.Trim();

        var hasPath = !string.IsNullOrWhiteSpace(normalizedPath);
        var hasUrl = normalizedUrl is not null;

        if (!hasPath && !hasUrl)
        {
            throw new ArgumentException("Provide either 'path' or 'url'.");
        }

        if (hasPath && hasUrl)
        {
            throw new ArgumentException("Provide only one of 'path' or 'url'.");
        }

        if (hasPath)
        {
            return normalizedPath!;
        }

        var downloaded = await fetcher.FetchAsync(normalizedUrl!, cancellationToken);

        try
        {
            fileAccess.Validate(downloaded);
        }
        catch (UnauthorizedAccessException)
        {
            throw new UnauthorizedAccessException(
                $"The download directory '{fetcher.RootDirectory}' is not allowed by the file access " +
                "policy. Add it to FileAccess:AllowedDirectories (or set FileAccess:Enabled=false).");
        }

        return downloaded;
    }

    /// <summary>
    /// Strips surrounding whitespace and quotes that Windows' "Copy as path" adds,
    /// so a pasted <c>"C:\docs\report.pdf"</c> resolves to the real file.
    /// </summary>
    internal static string NormalizePath(string path)
    {
        var result = path.Trim();

        while (result.Length >= 2 && result[0] == '"' && result[^1] == '"')
        {
            result = result[1..^1].Trim();
        }

        return result;
    }
}
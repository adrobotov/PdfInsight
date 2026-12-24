using System.ComponentModel;
using ModelContextProtocol.Server;
using PdfInsight.Core.Cache;

namespace PdfInsight.McpTools.Resources;

/// <summary>
/// Exposes the full parse result as an MCP resource under
/// <c>pdfinsight://cached/{sha1}</c>, where <paramref name="sha1"/> is the content
/// hash returned by <c>parse_pdf</c>. Clients can read the whole JSON (even when the
/// inline tool response was shaped or truncated) through the MCP resources API.
/// </summary>
[McpServerResourceType]
public sealed class CachedParseResultResource(IParseCache cache)
{
    [McpServerResource(
        Name = "Cached parse result",
        UriTemplate = "pdfinsight://cached/{sha1}",
        MimeType = "application/json")]
    [Description(
        "The complete parse_pdf result (JSON) for a file, addressed by the sha1 content " +
        "hash returned by parse_pdf. Use this when the inline tool response was truncated.")]
    public async Task<string> ReadAsync(
        [Description("SHA-1 content hash of the PDF (the sha1 field of parse_pdf).")] string sha1,
        CancellationToken cancellationToken)
    {
        var payload = await cache.TryReadBySha1Async(sha1, cancellationToken);
        return payload ?? throw new KeyNotFoundException(
            $"No cached parse result for sha1 '{sha1}'. Parse the file first (parse_pdf).");
    }
}

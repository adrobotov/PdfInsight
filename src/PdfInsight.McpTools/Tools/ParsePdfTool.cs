using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PdfInsight.Core.Pipeline;

namespace PdfInsight.McpTools.Tools;

[McpServerToolType]
public sealed class ParsePdfTool(PdfParsePipeline pipeline, PdfSourceResolver sources)
{
    [McpServerTool(Name = "parse_pdf", ReadOnly = true, Idempotent = true)]
    [Description(
        "Parses a PDF: text-layer extraction, page classification (text/scanned/mixed) and " +
        "per-block confidence scoring. In 'hybrid' mode, scanned pages and low-confidence " +
        "blocks are re-read by a local VLM (llama-server). In 'vlm' mode, every page is " +
        "rendered and transcribed by the VLM only (no text layer). Returns JSON: pages with markdown, " +
        "confidence, low_confidence_blocks (bbox + note) and a summary. " +
        "Use the low_confidence_blocks list to drive targeted inspect_region calls. " +
        "The document is given either as a local 'path' or as a remote 'url'.")]
    public Task<CallToolResult> ParsePdfAsync(
        [Description("Absolute path to the PDF file. Provide either 'path' or 'url', not both.")] string? path = null,
        [Description("Parse mode: 'fast' (text layer + scoring only), 'hybrid' (adds VLM repair) or 'vlm' (every page is transcribed by the VLM only, no text layer). Default: 'fast'.")] string mode = "fast",
        [Description("Optional page range, e.g. '5-20' or '1,3,7'. Empty = all pages.")] string? pages = null,
        [Description("Include per-block data (blocks, bbox, confidence). Default: true.")] bool includeBlocks = true,
        [Description("Include page markdown. Default: true.")] bool includeMarkdown = true,
        [Description("Maximum total markdown characters across returned pages; the response is cut and flagged truncated. Default: unlimited.")] int? maxChars = null,
        [Description("Maximum number of pages returned; the response is cut and flagged truncated. Default: all pages.")] int? pageSize = null,
        [Description("Include an MCP resource link to the full cached result (pdfinsight://cached/{sha1}). Default: true.")] bool includeResourceLinks = true,
        [Description("Absolute http(s) URL of a PDF to download and parse. Alternative to 'path'; provide exactly one of the two. Size and time are bounded by the Fetch configuration and private/loopback addresses are refused.")] string? url = null,
        IProgress<ProgressNotificationValue>? progress = null,
        CancellationToken cancellationToken = default) =>
        ToolResult.RunAsync(
            async () =>
            {
                var file = await sources.ResolveAsync(path, url, cancellationToken);
                var result = await pipeline.ParseAsync(file, mode, pages, ToolProgress.Adapt(progress), cancellationToken);
                return ParseResultShaper.Shape(result, includeBlocks, includeMarkdown, maxChars, pageSize);
            },
            cancellationToken,
            includeResourceLinks);
}

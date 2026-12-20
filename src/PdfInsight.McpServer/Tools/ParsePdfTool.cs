using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PdfInsight.Core.Pipeline;

namespace PdfInsight.McpServer.Tools;

[McpServerToolType]
public sealed class ParsePdfTool(PdfParsePipeline pipeline)
{
    [McpServerTool(Name = "parse_pdf", ReadOnly = true, Idempotent = true)]
    [Description(
        "Parses a PDF: text-layer extraction, page classification (text/scanned/mixed) and " +
        "per-block confidence scoring. In 'hybrid' mode, scanned pages and low-confidence " +
        "blocks are re-read by a local VLM (llama-server). Returns JSON: pages with markdown, " +
        "confidence, low_confidence_blocks (bbox + note) and a summary. " +
        "Use the low_confidence_blocks list to drive targeted inspect_region calls.")]
    public Task<CallToolResult> ParsePdfAsync(
        [Description("Absolute path to the PDF file.")] string path,
        [Description("Parse mode: 'fast' (text layer + scoring only) or 'hybrid' (adds VLM repair). Default: 'fast'.")] string mode = "fast",
        [Description("Optional page range, e.g. '5-20' or '1,3,7'. Empty = all pages.")] string? pages = null,
        CancellationToken cancellationToken = default) =>
        ToolResult.RunAsync(() => pipeline.ParseAsync(path, mode, pages, cancellationToken), cancellationToken);
}
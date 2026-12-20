using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PdfInsight.Core.Pipeline;

namespace PdfInsight.McpServer.Tools;

[McpServerToolType]
public sealed class InspectRegionTool(PdfParsePipeline pipeline)
{
    [McpServerTool(Name = "inspect_region", ReadOnly = true, Idempotent = true)]
    [Description(
        "Renders one page region of a PDF to PNG (via pdftoppm) and asks the local VLM " +
        "(llama-server, OpenAI-compatible API) to read it. Use bbox from parse_pdf's " +
        "low_confidence_blocks for targeted re-checks. Returns JSON with the VLM markdown, " +
        "engine name and the path of the rendered PNG.")]
    public Task<CallToolResult> InspectRegionAsync(
        [Description("Absolute path to the PDF file.")] string path,
        [Description("1-based page number.")] int page,
        [Description("Region as [x, y, w, h] in PDF points, origin bottom-left (same coordinates as low_confidence_blocks in parse_pdf). Empty = whole page.")] double[]? bbox = null,
        [Description("Optional custom instruction for the VLM; defaults to a structured extraction prompt.")] string? instruction = null,
        [Description("Render resolution in DPI. Defaults to the configured value (150).")] int? dpi = null,
        CancellationToken cancellationToken = default) =>
        ToolResult.RunAsync(
            () => pipeline.InspectRegionAsync(path, page, bbox, instruction, dpi, cancellationToken),
            cancellationToken);
}
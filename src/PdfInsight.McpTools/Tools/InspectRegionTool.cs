using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PdfInsight.Core.Pipeline;

namespace PdfInsight.McpTools.Tools;

[McpServerToolType]
public sealed class InspectRegionTool(PdfParsePipeline pipeline, PdfSourceResolver sources)
{
    [McpServerTool(Name = "inspect_region", ReadOnly = true, Idempotent = true)]
    [Description(
        "Renders one page region of a PDF to PNG (via pdftoppm) and asks the local VLM " +
        "(llama-server, OpenAI-compatible API) to read it. Use bbox from parse_pdf's " +
        "low_confidence_blocks for targeted re-checks. Returns JSON with the VLM markdown, " +
        "engine name and the path of the rendered PNG.")]
    public Task<CallToolResult> InspectRegionAsync(
        [Description("Absolute path to the PDF file. Provide either 'path' or 'url', not both.")] string? path = null,
        [Description("1-based page number. Default: 1.")] int page = 1,
        [Description("Region as [x, y, w, h] in PDF points, origin bottom-left (same coordinates as low_confidence_blocks in parse_pdf). Empty = whole page.")] double[]? bbox = null,
        [Description("Optional custom instruction for the VLM; defaults to a structured extraction prompt.")] string? instruction = null,
        [Description("Render resolution in DPI. Defaults to the configured value (150).")] int? dpi = null,
        [Description("Absolute http(s) URL of a PDF to download and inspect. Alternative to 'path'; provide exactly one of the two.")] string? url = null,
        CancellationToken cancellationToken = default) =>
        ToolResult.RunAsync(
            async () =>
            {
                var file = await sources.ResolveAsync(path, url, cancellationToken);
                return await pipeline.InspectRegionAsync(file, page, bbox, instruction, dpi, cancellationToken);
            },
            cancellationToken);
}

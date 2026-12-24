using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PdfInsight.Core.Pipeline;

namespace PdfInsight.McpTools.Tools;

[McpServerToolType]
public sealed class DiffEnginesTool(PdfParsePipeline pipeline, PdfSourceResolver sources)
{
    [McpServerTool(Name = "diff_engines", ReadOnly = true, Idempotent = true)]
    [Description(
        "Second opinion for a PDF: reads every selected page twice - once through the PDF " +
        "text layer, once through the local VLM on a rendered image - and reports how much " +
        "the two agree. Per page: similarity 0..1 (token-level Levenshtein), verdict " +
        "(agree/partial/disagree/vlm_only/text_only), token counts and the tokens that differ. " +
        "Use it to decide whether a document's embedded text can be trusted.")]
    public Task<CallToolResult> DiffEnginesAsync(
        [Description("Absolute path to the PDF file. Provide either 'path' or 'url', not both.")] string? path = null,
        [Description("Optional page range, e.g. '5-20' or '1,3,7'. Empty = all pages.")] string? pages = null,
        [Description("Render resolution in DPI for the VLM pass. Defaults to the configured value (150).")] int? dpi = null,
        [Description("Optional custom instruction for the VLM; defaults to a full-page extraction prompt.")] string? instruction = null,
        [Description("Absolute http(s) URL of a PDF to download and compare. Alternative to 'path'; provide exactly one of the two.")] string? url = null,
        IProgress<ProgressNotificationValue>? progress = null,
        CancellationToken cancellationToken = default) =>
        ToolResult.RunAsync(
            async () =>
            {
                var file = await sources.ResolveAsync(path, url, cancellationToken);
                return await pipeline.DiffEnginesAsync(file, pages, dpi, instruction, ToolProgress.Adapt(progress), cancellationToken);
            },
            cancellationToken);
}

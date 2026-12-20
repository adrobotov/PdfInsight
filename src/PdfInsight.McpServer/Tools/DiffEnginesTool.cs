using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PdfInsight.Core.Pipeline;

namespace PdfInsight.McpServer.Tools;

[McpServerToolType]
public sealed class DiffEnginesTool(PdfParsePipeline pipeline)
{
    [McpServerTool(Name = "diff_engines", ReadOnly = true, Idempotent = true)]
    [Description(
        "Second opinion for a PDF: reads every selected page twice - once through the PDF " +
        "text layer, once through the local VLM on a rendered image - and reports how much " +
        "the two agree. Per page: similarity 0..1 (token-level Levenshtein), verdict " +
        "(agree/partial/disagree/vlm_only/text_only), token counts and the tokens that differ. " +
        "Use it to decide whether a document's embedded text can be trusted.")]
    public Task<CallToolResult> DiffEnginesAsync(
        [Description("Absolute path to the PDF file.")] string path,
        [Description("Optional page range, e.g. '5-20' or '1,3,7'. Empty = all pages.")] string? pages = null,
        [Description("Render resolution in DPI for the VLM pass. Defaults to the configured value (150).")] int? dpi = null,
        [Description("Optional custom instruction for the VLM; defaults to a full-page extraction prompt.")] string? instruction = null,
        CancellationToken cancellationToken = default) =>
        ToolResult.RunAsync(
            () => pipeline.DiffEnginesAsync(path, pages, dpi, instruction, cancellationToken),
            cancellationToken);
}
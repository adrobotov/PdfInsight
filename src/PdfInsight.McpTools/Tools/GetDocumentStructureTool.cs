using System.ComponentModel;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using PdfInsight.Core.Pipeline;

namespace PdfInsight.McpTools.Tools;

[McpServerToolType]
public sealed class GetDocumentStructureTool(DocumentStructureService structure, PdfSourceResolver sources)
{
    [McpServerTool(Name = "get_document_structure", ReadOnly = true, Idempotent = true)]
    [Description(
        "Reads the structural layer of a PDF: the outline (bookmarks tree with target pages), " +
        "hyperlinks (uri + link text + bounds), non-link annotations (type, content, bounds) " +
        "and placed images (pixel size + bounds). Returns JSON with file, pages_total, outline, " +
        "links, annotations and images. Use it to navigate a document or to see which pages " +
        "carry scans/images before choosing parse_pdf page ranges.")]
    public Task<CallToolResult> GetDocumentStructureAsync(
        [Description("Absolute path to the PDF file. Provide either 'path' or 'url', not both.")] string? path = null,
        [Description("Optional page range for links, annotations and images, e.g. '5-20' or '1,3,7'. Empty = all pages. The outline always covers the whole document.")] string? pages = null,
        [Description("Absolute http(s) URL of a PDF to download and inspect. Alternative to 'path'; provide exactly one of the two.")] string? url = null,
        CancellationToken cancellationToken = default) =>
        ToolResult.RunAsync(
            async () =>
            {
                var file = await sources.ResolveAsync(path, url, cancellationToken);
                return await structure.GetStructureAsync(file, pages, cancellationToken);
            },
            cancellationToken);
}
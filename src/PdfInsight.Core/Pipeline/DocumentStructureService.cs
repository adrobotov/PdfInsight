using PdfInsight.Core.Models;
using PdfInsight.Core.Parsing;
using PdfInsight.Core.Security;

namespace PdfInsight.Core.Pipeline;

/// <summary>
/// Entry point for <c>get_document_structure</c>: enforces the file access policy and
/// runs the PdfPig structure extraction off the caller thread.
/// </summary>
public sealed class DocumentStructureService(
    PdfStructureExtractor extractor,
    IFileAccessPolicy fileAccessPolicy)
{
    public async Task<DocumentStructure> GetStructureAsync(
        string path,
        string? pages = null,
        CancellationToken cancellationToken = default)
    {
        fileAccessPolicy.Validate(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("PDF file not found.", path);
        }

        return await Task.Run(() => extractor.Extract(path, pages), cancellationToken);
    }
}
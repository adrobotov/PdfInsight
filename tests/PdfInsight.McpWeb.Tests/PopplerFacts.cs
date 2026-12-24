using PdfInsight.Core.Rendering;
using Xunit;

namespace PdfInsight.McpWeb.Tests;

/// <summary>
/// Skips a test when pdftoppm (Poppler) is not installed, matching the convention
/// used by the other test projects.
/// </summary>
public sealed class PopplerFactAttribute : FactAttribute
{
    public PopplerFactAttribute()
    {
        if (PopplerLocator.Find(skipOnMissing: true) is null)
        {
            Skip = "pdftoppm (Poppler) is not installed; set PDFINSIGHT_TEST_POPPLER or install poppler-utils.";
        }
    }
}

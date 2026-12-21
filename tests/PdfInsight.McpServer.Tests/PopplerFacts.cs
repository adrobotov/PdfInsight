using PdfInsight.Core.Rendering;
using Xunit;

namespace PdfInsight.McpServer.Tests;

/// <summary>
/// A <see cref="FactAttribute"/> that skips the test when pdftoppm (Poppler) is not
/// installed. Use this instead of <c>[Fact]</c> for tests that rasterise pages, so a
/// missing Poppler produces an explicit Skip rather than a silent pass or a crash.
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

/// <summary>
/// A <see cref="TheoryAttribute"/> that skips the theory when pdftoppm (Poppler) is
/// not installed. Use for parameterised tests that need rasterisation.
/// </summary>
public sealed class PopplerTheoryAttribute : TheoryAttribute
{
    public PopplerTheoryAttribute()
    {
        if (PopplerLocator.Find(skipOnMissing: true) is null)
        {
            Skip = "pdftoppm (Poppler) is not installed; set PDFINSIGHT_TEST_POPPLER or install poppler-utils.";
        }
    }
}
using PdfInsight.Core.Models;
using PdfInsight.Core.Rendering;
using PdfInsight.Tests.Support;

namespace PdfInsight.Tests;

/// <summary>
/// Integration test against the real pdftoppm. Verifies that the crop
/// conversion (PDF points, bottom-left origin -> pdftoppm pixels, top-left
/// origin) produces a PNG of the expected size.
/// </summary>
public class PdfRendererTests : IDisposable
{
    private readonly List<string> _tempFiles = [];

    private static (int Width, int Height) ReadPngSize(byte[] png)
    {
        // PNG: 8-byte signature, IHDR chunk: length(4) + "IHDR"(4) + width(4) + height(4).
        if (png.Length < 24)
        {
            throw new InvalidDataException("Not a PNG.");
        }

        var width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        var height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
        return (width, height);
    }

    [PopplerFact]
    public async Task Crop_renders_region_with_expected_size()
    {
        // [PopplerFact] skips this test when pdftoppm is absent, so Find() is non-null here.
        var poppler = PopplerLocator.Find()!;

        var path = MinimalPdfBuilder.WriteToTempFile("Crop test");
        _tempFiles.Add(path);

        const int dpi = 72; // 1 pt == 1 px, keeps the assertion simple.
        var renderer = new PdfRenderer(new RenderingOptions { PopplerPath = poppler, Dpi = dpi });

        // Page is 612x792 pt. A 200x50 pt region must render as ~200x50 px.
        var crop = new PdfRect(72, 640, 200, 50);
        var png = await renderer.RenderPageAsync(path, 1, 792, dpi, crop);

        var (width, height) = ReadPngSize(png);
        Assert.InRange(width, 195, 205);
        Assert.InRange(height, 45, 55);
    }

    [PopplerFact]
    public async Task Full_page_render_matches_page_size()
    {
        // [PopplerFact] skips this test when pdftoppm is absent, so Find() is non-null here.
        var poppler = PopplerLocator.Find()!;

        var path = MinimalPdfBuilder.WriteToTempFile("Full page");
        _tempFiles.Add(path);

        const int dpi = 72;
        var renderer = new PdfRenderer(new RenderingOptions { PopplerPath = poppler, Dpi = dpi });

        var png = await renderer.RenderPageAsync(path, 1, 792, dpi);

        var (width, height) = ReadPngSize(png);
        Assert.InRange(width, 607, 617);
        Assert.InRange(height, 787, 797);
    }

    [PopplerFact]
    public async Task Caller_cancellation_propagates_instead_of_timeout()
    {
        // [PopplerFact] skips this test when pdftoppm is absent, so Find() is non-null here.
        var poppler = PopplerLocator.Find()!;

        var path = MinimalPdfBuilder.WriteToTempFile("Cancel test");
        _tempFiles.Add(path);

        var renderer = new PdfRenderer(new RenderingOptions { PopplerPath = poppler });
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // A cancelled caller token must surface as OperationCanceledException, not be
        // re-labelled as a render timeout.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => renderer.RenderPageAsync(path, 1, 792, 72, null, cts.Token));
    }

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            File.Delete(file);
        }
    }
}
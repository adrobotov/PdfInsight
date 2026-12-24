using Microsoft.Extensions.Options;
using PdfInsight.Core.Models;
using PdfInsight.Core.Rendering;
using PdfInsight.Core.Security;
using PdfInsight.Core.Vlm;

namespace PdfInsight.Core.Pipeline;

/// <summary>Renders one page (or region) and asks the VLM to read it.</summary>
internal sealed class RegionInspectionService(
    IFileAccessPolicy fileAccessPolicy,
    PdfRenderer renderer,
    IVlmEngine vlm,
    VlmConcurrencyLimiter vlmLimiter,
    IOptions<VlmOptions> vlmOptions,
    TempPngStore tempPng)
{
    public async Task<RegionInspection> InspectAsync(
        string path,
        int pageNumber,
        double[]? bbox,
        string? instruction,
        int? dpi,
        CancellationToken cancellationToken = default)
    {
        fileAccessPolicy.Validate(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("PDF file not found.", path);
        }

        if (pageNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page numbers start at 1.");
        }

        PdfRect? crop = null;
        if (bbox is { Length: 4 } region)
        {
            crop = new PdfRect(region[0], region[1], region[2], region[3]);
        }
        else if (bbox is not null)
        {
            throw new ArgumentException("bbox must be [x, y, w, h] in PDF points.", nameof(bbox));
        }

        // Respect Vlm:Enabled setting before doing any expensive work: when disabled,
        // return a clear error instead of rendering a PNG and then failing.
        if (!vlmOptions.Value.Enabled)
        {
            throw new InvalidOperationException("VLM is disabled (Vlm:Enabled=false). inspect_region requires VLM.");
        }

        var pageHeight = GetPageHeight(path, pageNumber, cancellationToken);
        var effectiveDpi = dpi ?? renderer.Options.Dpi;
        var png = await renderer.RenderPageAsync(path, pageNumber, pageHeight, effectiveDpi, crop, cancellationToken);

        var effectiveInstruction = string.IsNullOrWhiteSpace(instruction)
            ? (crop is null ? VlmPrompts.Page : VlmPrompts.Region)
            : instruction;

        await vlmLimiter.AcquireAsync(cancellationToken);
        string markdown;
        try
        {
            markdown = await vlm.ExtractAsync(png, effectiveInstruction, cancellationToken);
        }
        finally
        {
            vlmLimiter.Release();
        }

        var imagePath = await tempPng.SaveAsync(png, cancellationToken);
        return new RegionInspection(
            Path.GetFileName(path),
            pageNumber,
            bbox,
            effectiveDpi,
            $"vlm:{vlmOptions.Value.Model}",
            markdown,
            imagePath);
    }

    private static double GetPageHeight(string path, int pageNumber, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // PdfPig does not close a caller-supplied stream, so own it explicitly:
        // leaving it open keeps the PDF locked on Windows.
        using var stream = File.OpenRead(path);
        using var document = UglyToad.PdfPig.PdfDocument.Open(stream);
        return document.GetPage(pageNumber).Height;
    }
}

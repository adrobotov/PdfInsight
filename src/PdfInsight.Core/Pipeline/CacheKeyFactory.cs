using Microsoft.Extensions.Options;
using PdfInsight.Core.Cache;
using PdfInsight.Core.Models;
using PdfInsight.Core.Rendering;
using PdfInsight.Core.Routing;
using PdfInsight.Core.Scoring;
using PdfInsight.Core.Vlm;

namespace PdfInsight.Core.Pipeline;

/// <summary>
/// Builds cache keys from the file identity and the settings that affect output.
/// When any significant option changes, the key changes and stale entries are invalidated.
/// </summary>
internal sealed class CacheKeyFactory(
    IOptions<ScoringOptions> scoringOptions,
    IOptions<VlmOptions> vlmOptions,
    PdfRenderer renderer,
    PageRouter router,
    IOptions<PipelineOptions> pipelineOptions)
{
    public ParseCacheKey CreateParseKey(FileInfo file, string mode, string? pages) =>
        new(file.FullName, file.LastWriteTimeUtc, file.Length, mode, pages, BuildScoringVariant());

    public ParseCacheKey CreateDiffKey(FileInfo file, string? pages, int dpi, string? instruction) =>
        new(
            file.FullName,
            file.LastWriteTimeUtc,
            file.Length,
            "diff",
            pages,
            $"dpi:{dpi}|{instruction ?? string.Empty}|{BuildScoringVariant()}");

    /// <summary>
    /// Key for the rendered PNG cache (CORE-17): the same page rendered at the same DPI
    /// with the same crop is identical for a given file version, regardless of whether
    /// diff_engines or hybrid repair asked for it.
    /// </summary>
    public string CreatePngKey(FileInfo file, int page, int dpi, PdfRect? crop) =>
        $"{file.FullName}|{file.LastWriteTimeUtc.Ticks}|{file.Length}" +
        $"|p:{page}|dpi:{dpi}|crop:{(crop is { } region ? $"{region.X:F2},{region.Y:F2},{region.Width:F2},{region.Height:F2}" : "page")}";

    /// <summary>
    /// Variant string encoding the scoring/DPI/VLM settings that affect parse output.
    /// </summary>
    public string BuildScoringVariant()
    {
        var scoring = scoringOptions.Value;
        var vlm = vlmOptions.Value;
        var pipeline = pipelineOptions.Value;
        return $"scoring:{scoring.LowConfidenceThreshold:F2}|{scoring.DigitRatioThreshold:F2}|{scoring.SpecialCharRatioThreshold:F2}|{scoring.FragmentedWordLength:F2}" +
               $"|dpi:{renderer.Options.Dpi}|vlm:{vlm.Enabled}|model:{vlm.Model}|temp:{vlm.Temperature:F2}|maxTokens:{vlm.MaxTokens}" +
               $"|scanned:{pipeline.SendScannedPagesToVlm}|minChars:{router.Options.MinTextChars}|prompt:{VlmPrompts.SchemaVersion}";
    }
}

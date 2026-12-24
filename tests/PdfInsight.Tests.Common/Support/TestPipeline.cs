using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Cache;
using PdfInsight.Core.Parsing;
using PdfInsight.Core.Pipeline;
using PdfInsight.Core.Rendering;
using PdfInsight.Core.Routing;
using PdfInsight.Core.Scoring;
using PdfInsight.Core.Security;
using PdfInsight.Core.Vlm;

namespace PdfInsight.Tests.Support;

/// <summary>Builds a <see cref="PdfParsePipeline"/> wired to a specific llama-server URL.</summary>
public static class TestPipeline
{
    public static PdfParsePipeline Create(
        string baseUrl,
        string cacheDirectory,
        string? popplerPath = null,
        bool vlmEnabled = true,
        PipelineOptions? pipelineOptions = null,
        VlmOptions? vlmOptions = null,
        RouterOptions? routerOptions = null,
        ScoringOptions? scoringOptions = null)
    {
        var effectiveVlmOptions = vlmOptions ?? new VlmOptions { Enabled = vlmEnabled, BaseUrl = baseUrl };
        var effectiveRouterOptions = routerOptions ?? new RouterOptions();
        var effectiveScoringOptions = scoringOptions ?? new ScoringOptions();
        var renderingOptions = new RenderingOptions
        {
            PopplerPath = popplerPath ?? "pdftoppm",
            Dpi = 72,
        };

        var effectivePipelineOptions = pipelineOptions ?? new PipelineOptions();
        return new PdfParsePipeline(
            new PdfTextExtractor(),
            new PageRouter(effectiveRouterOptions),
            new ConfidenceScorer(effectiveScoringOptions),
            new PdfRenderer(renderingOptions),
            new VlmClient(new HttpClient { BaseAddress = new Uri(baseUrl) }, effectiveVlmOptions),
            new FileParseCache(cacheDirectory),
            new PngCache(cacheDirectory),
            new AllowAllFileAccessPolicy(),
            new VlmConcurrencyLimiter(effectivePipelineOptions.MaxParallelVlm),
            Options.Create(effectiveScoringOptions),
            Options.Create(effectiveVlmOptions),
            Options.Create(effectivePipelineOptions),
            NullLogger<PdfParsePipeline>.Instance);
    }

    public static string NewCacheDirectory() =>
        Path.Combine(Path.GetTempPath(), $"pdfinsight-cache-{Guid.NewGuid():N}");
}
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
        PipelineOptions? pipelineOptions = null)
    {
        var vlmOptions = new VlmOptions { Enabled = vlmEnabled, BaseUrl = baseUrl };
        var renderingOptions = new RenderingOptions
        {
            PopplerPath = popplerPath ?? "pdftoppm",
            Dpi = 72,
        };

        var effectivePipelineOptions = pipelineOptions ?? new PipelineOptions();
        return new PdfParsePipeline(
            new PdfTextExtractor(),
            new PageRouter(new RouterOptions()),
            new ConfidenceScorer(new ScoringOptions()),
            new PdfRenderer(renderingOptions),
            new VlmClient(new HttpClient { BaseAddress = new Uri(baseUrl) }, vlmOptions),
            new FileParseCache(cacheDirectory),
            new AllowAllFileAccessPolicy(),
            new VlmConcurrencyLimiter(effectivePipelineOptions.MaxParallelVlm),
            Options.Create(new ScoringOptions()),
            Options.Create(vlmOptions),
            Options.Create(effectivePipelineOptions),
            NullLogger<PdfParsePipeline>.Instance);
    }

    public static string NewCacheDirectory() =>
        Path.Combine(Path.GetTempPath(), $"pdfinsight-cache-{Guid.NewGuid():N}");
}
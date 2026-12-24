using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Cache;
using PdfInsight.Core.Comparison;
using PdfInsight.Core.Models;
using PdfInsight.Core.Parsing;
using PdfInsight.Core.Rendering;
using PdfInsight.Core.Routing;
using PdfInsight.Core.Scoring;
using PdfInsight.Core.Security;
using PdfInsight.Core.Vlm;

namespace PdfInsight.Core.Pipeline;

public sealed class PipelineOptions
{
    /// <summary>Maximum number of concurrent VLM requests (CPU-bound inference).</summary>
    public int MaxParallelVlm { get; set; } = 2;

    /// <summary>Pages without a text layer are sent to the VLM as whole pages.</summary>
    public bool SendScannedPagesToVlm { get; set; } = true;

    /// <summary>
    /// Maximum number of VLM calls per document. When exceeded, remaining pages
    /// are marked as "skipped" instead of calling VLM. 0 means unlimited.
    /// </summary>
    public int MaxVlmCallsPerDocument { get; set; } = 0;
}

/// <summary>Result of <c>inspect_region</c>: VLM reading of one page region.</summary>
public sealed record RegionInspection(
    string File,
    int Page,
    double[]? Bbox,
    int Dpi,
    string Engine,
    string Markdown,
    string? ImagePath);

public sealed class PdfParsePipeline
{
    // The actual work lives in small services; the pipeline only orchestrates them.
    private readonly PdfTextExtractor _extractor;
    private readonly PageRouter _router;
    private readonly IParseCache _cache;
    private readonly IFileAccessPolicy _fileAccessPolicy;
    private readonly IOptions<VlmOptions> _vlmOptions;
    private readonly ILogger<PdfParsePipeline> _logger;

    private readonly CacheKeyFactory _cacheKeys;
    private readonly TextLayerPageBuilder _pages;
    private readonly VlmRepairService _repair;
    private readonly VlmTranscriptionService _transcription;
    private readonly RegionInspectionService _regions;
    private readonly DiffService _diff;
    private readonly VlmUsageTracker _vlmTracker;

    public PdfParsePipeline(
        PdfTextExtractor extractor,
        PageRouter router,
        ConfidenceScorer scorer,
        PdfRenderer renderer,
        IVlmEngine vlm,
        IParseCache cache,
        PngCache pngCache,
        IFileAccessPolicy fileAccessPolicy,
        VlmConcurrencyLimiter vlmLimiter,
        IOptions<ScoringOptions> scoringOptions,
        IOptions<VlmOptions> vlmOptions,
        IOptions<PipelineOptions> pipelineOptions,
        ILogger<PdfParsePipeline> logger)
    {
        _extractor = extractor;
        _router = router;
        _cache = cache;
        _fileAccessPolicy = fileAccessPolicy;
        _vlmOptions = vlmOptions;
        _logger = logger;

        // Create VLM usage tracker and wrap the VLM engine to track usage
        _vlmTracker = new VlmUsageTracker();
        var trackedVlm = new TrackedVlmEngine(vlm, _vlmTracker, logger);

        var tempPng = new TempPngStore(renderer.Options);
        _cacheKeys = new CacheKeyFactory(scoringOptions, vlmOptions, renderer, router, pipelineOptions);
        _pages = new TextLayerPageBuilder(router, scorer, scoringOptions);
        _repair = new VlmRepairService(renderer, trackedVlm, vlmLimiter, scorer, pngCache, _cacheKeys, vlmOptions, scoringOptions, pipelineOptions, logger);
        _transcription = new VlmTranscriptionService(renderer, trackedVlm, vlmLimiter, pngCache, _cacheKeys, vlmOptions, pipelineOptions, logger);
        _regions = new RegionInspectionService(fileAccessPolicy, renderer, trackedVlm, vlmLimiter, vlmOptions, tempPng);
        _diff = new DiffService(
            extractor, router, renderer, trackedVlm, cache, pngCache, fileAccessPolicy, vlmLimiter,
            vlmOptions, pipelineOptions, _cacheKeys, logger);
    }

    public async Task<ParseResult> ParseAsync(
        string path,
        string mode = "fast",
        string? pages = null,
        IProgress<PipelineProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        _fileAccessPolicy.Validate(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("PDF file not found.", path);
        }

        if (mode is not ("fast" or "hybrid" or "vlm"))
        {
            throw new ArgumentException($"Unknown mode '{mode}'. Use 'fast', 'hybrid' or 'vlm'.", nameof(mode));
        }

        // 'vlm' mode reads every page through the model; without VLM there is no
        // fallback, so fail fast instead of rendering pages and failing later.
        if (mode == "vlm" && !_vlmOptions.Value.Enabled)
        {
            throw new InvalidOperationException("VLM is disabled (Vlm:Enabled=false). parse_pdf mode 'vlm' requires VLM.");
        }

        var fileInfo = new FileInfo(path);
        var cacheKey = _cacheKeys.CreateParseKey(fileInfo, mode, pages);

        var cached = await _cache.TryReadAsync(cacheKey, cancellationToken);
        if (cached is not null)
        {
            try
            {
                var parsed = System.Text.Json.JsonSerializer.Deserialize<ParseResult>(cached);
                if (parsed is not null)
                {
                    _logger.LogDebug("Cache hit for {Path} ({Mode}).", path, mode);
                    progress?.Report(new PipelineProgress(1, 1, "Cache hit"));
                    return parsed;
                }
            }
            catch (System.Text.Json.JsonException)
            {
                // Corrupted cache entry: fall through, re-parse, and overwrite below.
                _logger.LogDebug("Discarding corrupted cache entry for {Path} ({Mode}).", path, mode);
            }
        }

        // One document open for both page count and extraction: GetPageCount would
        // otherwise reopen the file just to resolve the page range.
        var (pageCount, extracted, documentInfo) = await Task.Run(
            () => _extractor.Extract(path, pages),
            cancellationToken);

        progress?.Report(new PipelineProgress(0, extracted.Count, $"Extracted {extracted.Count} pages"));

        // Page heights are already in the extracted pages; reuse them instead of
        // reopening the document again during VLM repair.
        var heights = extracted.ToDictionary(page => page.Number, page => page.Height);

        // Detect the dominant writing system (script) and language from the text layer.
        // The script steers the VLM prompt during hybrid repair below; the language is
        // surfaced as a document hint. They are kept separate: a Cyrillic document is
        // "ru"/"cyrillic", a Latin one is typically "en"/"latin".
        var text = string.Join(' ', extracted.Select(page => page.Text));
        var script = _router.DetectScript(text);
        var language = LanguageDetector.Detect(text);
        if (script is not "unknown" || language is not "unknown")
        {
            documentInfo = documentInfo with
            {
                Language = language is "unknown" ? null : language,
                Script = script is "unknown" ? null : script,
            };
        }

        var results = new List<ParsedPage>(extracted.Count);
        if (mode == "vlm")
        {
            // Model-only mode: the text layer is not read for the result; every page
            // is rendered whole and transcribed by the VLM below. Classification is
            // kept as page metadata only.
            foreach (var page in extracted)
            {
                results.Add(new ParsedPage
                {
                    Page = page.Number,
                    Kind = _router.Classify(page.Text, page.ImageCount),
                    Engine = "vlm",
                    Markdown = string.Empty,
                    Confidence = 0,
                });
            }

            await _transcription.TranscribeAsync(path, results, script, heights, progress, cancellationToken);
        }
        else
        {
            for (var i = 0; i < extracted.Count; i++)
            {
                results.Add(_pages.Build(extracted[i]));
                progress?.Report(new PipelineProgress(i + 1, extracted.Count, $"Scored page {extracted[i].Number}"));
            }

            if (mode == "hybrid" && _vlmOptions.Value.Enabled)
            {
                await _repair.RepairAsync(path, results, script, heights, progress, cancellationToken);
            }
        }

        var sha1 = await ComputeSha1Async(path, cancellationToken);
        var summary = _vlmTracker.CreateSummary(
            results.Count(p => p.Error is null && p.Engine != "vlm"),
            results.Count(p => p.Engine == "vlm" && p.Error is null),
            results.Count(p => p.Error is not null));

        var result = new ParseResult
        {
            File = fileInfo.Name,
            Mtime = fileInfo.LastWriteTimeUtc,
            Sha1 = sha1,
            PagesTotal = pageCount,
            Pages = results,
            Summary = summary,
            DocumentInfo = documentInfo,
        };

        var payload = System.Text.Json.JsonSerializer.Serialize(result);
        await _cache.WriteAsync(cacheKey, payload, cancellationToken);
        if (result.Sha1 is not null)
        {
            // Full (unshaped) result addressable by content hash for the
            // pdfinsight://cached/{sha1} MCP resource.
            await _cache.WriteBySha1Async(result.Sha1, payload, cancellationToken);
        }

        progress?.Report(new PipelineProgress(1, 1, "Done"));
        return result;
    }

    /// <summary>Renders one page (or region) and asks the VLM to read it.</summary>
    public Task<RegionInspection> InspectRegionAsync(
        string path,
        int pageNumber,
        double[]? bbox,
        string? instruction,
        int? dpi,
        CancellationToken cancellationToken = default) =>
        _regions.InspectAsync(path, pageNumber, bbox, instruction, dpi, cancellationToken);

    /// <summary>
    /// Compares the PDF text layer against the VLM's reading of the same pages,
    /// page by page, and reports how much they agree.
    /// </summary>
    public Task<DiffResult> DiffEnginesAsync(
        string path,
        string? pages = null,
        int? dpi = null,
        string? instruction = null,
        CancellationToken cancellationToken = default) =>
        _diff.DiffAsync(path, pages, dpi, instruction, null, cancellationToken);

    /// <summary>Same as <see cref="DiffEnginesAsync"/> with optional progress reporting.</summary>
    public Task<DiffResult> DiffEnginesAsync(
        string path,
        string? pages = null,
        int? dpi = null,
        string? instruction = null,
        IProgress<PipelineProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        _diff.DiffAsync(path, pages, dpi, instruction, progress, cancellationToken);

    private static async Task<string?> ComputeSha1Async(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(path);
            var hash = await System.Security.Cryptography.SHA1.HashDataAsync(stream, cancellationToken);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
        catch (IOException)
        {
            return null;
        }
    }

}
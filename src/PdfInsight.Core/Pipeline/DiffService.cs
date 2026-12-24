using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Cache;
using PdfInsight.Core.Comparison;
using PdfInsight.Core.Models;
using PdfInsight.Core.Parsing;
using PdfInsight.Core.Rendering;
using PdfInsight.Core.Routing;
using PdfInsight.Core.Security;
using PdfInsight.Core.Vlm;

namespace PdfInsight.Core.Pipeline;

/// <summary>
/// Compares the PDF text layer against the VLM's reading of the same pages,
/// page by page, and reports how much they agree.
/// </summary>
internal sealed class DiffService(
    PdfTextExtractor extractor,
    PageRouter router,
    PdfRenderer renderer,
    IVlmEngine vlm,
    IParseCache cache,
    PngCache pngCache,
    IFileAccessPolicy fileAccessPolicy,
    VlmConcurrencyLimiter vlmLimiter,
    IOptions<VlmOptions> vlmOptions,
    IOptions<PipelineOptions> pipelineOptions,
    CacheKeyFactory cacheKeys,
    ILogger logger)
{
    public async Task<DiffResult> DiffAsync(
        string path,
        string? pages = null,
        int? dpi = null,
        string? instruction = null,
        IProgress<PipelineProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        fileAccessPolicy.Validate(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("PDF file not found.", path);
        }

        var fileInfo = new FileInfo(path);
        var effectiveDpi = dpi ?? renderer.Options.Dpi;
        var cacheKey = cacheKeys.CreateDiffKey(fileInfo, pages, effectiveDpi, instruction);

        var cached = await cache.TryReadAsync(cacheKey, cancellationToken);
        if (cached is not null)
        {
            try
            {
                var parsed = System.Text.Json.JsonSerializer.Deserialize<DiffResult>(cached);
                if (parsed is not null)
                {
                    logger.LogDebug("Cache hit for {Path} (diff).", path);
                    return parsed;
                }
            }
            catch (System.Text.Json.JsonException)
            {
                // Corrupted cache entry: fall through, re-compare, and overwrite below.
                logger.LogDebug("Discarding corrupted cache entry for {Path} (diff).", path);
            }
        }

        var (pageCount, extracted, _) = await Task.Run(
            () => extractor.Extract(path, pages),
            cancellationToken);

        progress?.Report(new PipelineProgress(0, extracted.Count, $"Extracted {extracted.Count} pages"));

        if (!await vlm.IsAvailableAsync(cancellationToken))
        {
            logger.LogWarning("diff_engines: VLM is not available at {BaseUrl}.", vlmOptions.Value.BaseUrl);
            return new DiffResult
            {
                File = fileInfo.Name,
                Mtime = fileInfo.LastWriteTimeUtc,
                PagesTotal = pageCount,
                VlmAvailable = false,
                Pages = extracted
                    .Select(page => new PageComparison
                    {
                        Page = page.Number,
                        Kind = router.Classify(page.Text, page.ImageCount),
                        Verdict = "error",
                        Similarity = 0,
                        Error = $"VLM unavailable at {vlmOptions.Value.BaseUrl}",
                    })
                    .ToList(),
                Summary = new DiffSummary
                {
                    PagesFailed = extracted.Count,
                    PagesCompared = 0,
                },
            };
        }

        var heights = extracted.ToDictionary(page => page.Number, page => page.Height);
        var script = router.DetectScript(string.Join(' ', extracted.Select(page => page.Text)));
        var effectiveInstruction = VlmPrompts.WithScriptHint(
            string.IsNullOrWhiteSpace(instruction) ? VlmPrompts.Page : instruction,
            script);
        var comparisons = new ConcurrentDictionary<int, PageComparison>();
        var done = 0;

        await Parallel.ForEachAsync(
            extracted,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = pipelineOptions.Value.MaxParallelVlm,
                CancellationToken = cancellationToken,
            },
            async (page, token) =>
            {
                await vlmLimiter.AcquireAsync(token);
                try
                {
                    comparisons[page.Number] = await ComparePage(path, page, heights, effectiveDpi, effectiveInstruction, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "diff_engines failed for page {Page}.", page.Number);
                    comparisons[page.Number] = new PageComparison
                    {
                        Page = page.Number,
                        Kind = router.Classify(page.Text, page.ImageCount),
                        Verdict = "error",
                        Similarity = 0,
                        Error = ex.Message,
                    };
                }
                finally
                {
                    vlmLimiter.Release();
                    progress?.Report(new PipelineProgress(
                        Interlocked.Increment(ref done), extracted.Count, $"Compared page {page.Number}"));
                }
            });

        var ordered = extracted
            .Select(page => comparisons.GetValueOrDefault(page.Number))
            .Where(comparison => comparison is not null)
            .Select(comparison => comparison!)
            .ToList();

        var result = new DiffResult
        {
            File = fileInfo.Name,
            Mtime = fileInfo.LastWriteTimeUtc,
            PagesTotal = pageCount,
            VlmAvailable = true,
            Pages = ordered,
            Summary = ResultSummarizer.BuildDiffSummary(ordered),
        };

        var payload = System.Text.Json.JsonSerializer.Serialize(result);
        await cache.WriteAsync(cacheKey, payload, cancellationToken);
        return result;
    }

    private async Task<PageComparison> ComparePage(
        string path,
        ExtractedPage page,
        IReadOnlyDictionary<int, double> heights,
        int dpi,
        string instruction,
        CancellationToken cancellationToken)
    {
        heights.TryGetValue(page.Number, out var pageHeight);
        var fileInfo = new FileInfo(path);
        var png = await pngCache.GetOrAddAsync(
            cacheKeys.CreatePngKey(fileInfo, page.Number, dpi, crop: null),
            token => renderer.RenderPageAsync(path, page.Number, pageHeight, dpi, crop: null, token),
            cancellationToken);
        var vlmText = await vlm.ExtractAsync(png, instruction, cancellationToken);

        var textTokens = TextComparer.Tokenize(page.Text);
        var vlmTokens = TextComparer.Tokenize(vlmText);
        var alignment = TextComparer.Align(textTokens, vlmTokens);

        return new PageComparison
        {
            Page = page.Number,
            Kind = router.Classify(page.Text, page.ImageCount),
            Verdict = TextComparer.Verdict(
                alignment.Similarity,
                textTokens.Count == 0,
                vlmTokens.Count == 0),
            Similarity = alignment.Similarity,
            TextLayerTokens = textTokens.Count,
            VlmTokens = vlmTokens.Count,
            TextLayerChars = page.Text.Length,
            VlmChars = vlmText.Length,
            MissingInVlm = alignment.MissingInB,
            ExtraInVlm = alignment.ExtraInB,
            Approximate = !alignment.Exact,
        };
    }
}

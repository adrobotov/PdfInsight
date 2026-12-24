using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Models;
using PdfInsight.Core.Rendering;
using PdfInsight.Core.Vlm;

namespace PdfInsight.Core.Pipeline;

/// <summary>
/// Transcribes every page through the VLM in 'vlm' mode: the text layer is not used
/// for the result, each page is rendered whole and read by the model. There is no
/// fallback: pages the model cannot read are marked with an error instead.
/// </summary>
internal sealed class VlmTranscriptionService(
    PdfRenderer renderer,
    IVlmEngine vlm,
    VlmConcurrencyLimiter vlmLimiter,
    PngCache pngCache,
    CacheKeyFactory cacheKeys,
    IOptions<VlmOptions> vlmOptions,
    IOptions<PipelineOptions> pipelineOptions,
    ILogger logger)
{
    public async Task TranscribeAsync(
        string path,
        List<ParsedPage> pages,
        string script,
        IReadOnlyDictionary<int, double> heights,
        IProgress<PipelineProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!await vlm.IsAvailableAsync(cancellationToken))
        {
            logger.LogWarning("VLM is not available at {BaseUrl}; mode 'vlm' cannot transcribe pages.",
                vlmOptions.Value.BaseUrl);

            for (var i = 0; i < pages.Count; i++)
            {
                pages[i] = pages[i] with { Error = $"VLM unavailable at {vlmOptions.Value.BaseUrl}" };
            }

            return;
        }

        // Create budget tracker for this document
        var budget = new VlmCallBudget(pipelineOptions.Value.MaxVlmCallsPerDocument);
        var transcribed = new ConcurrentDictionary<int, ParsedPage>();
        var done = 0;
        progress?.Report(new PipelineProgress(0, pages.Count, $"Transcribing {pages.Count} pages"));

        await Parallel.ForEachAsync(
            pages,
            new ParallelOptions { MaxDegreeOfParallelism = pipelineOptions.Value.MaxParallelVlm, CancellationToken = cancellationToken },
            async (page, token) =>
            {
                // Check budget before making VLM call
                if (!budget.TryReserve())
                {
                    logger.LogWarning("VLM call budget exhausted for page {Page}; skipping.", page.Page);
                    transcribed[page.Page] = page with { Error = "VLM budget exhausted" };
                    return;
                }

                await vlmLimiter.AcquireAsync(token);
                try
                {
                    transcribed[page.Page] = await TranscribePageAsync(path, page, heights, script, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "VLM transcription failed for page {Page}.", page.Page);
                    transcribed[page.Page] = page with { Error = ex.Message };
                }
                finally
                {
                    vlmLimiter.Release();
                    progress?.Report(new PipelineProgress(
                        Interlocked.Increment(ref done), pages.Count, $"Transcribed page {page.Page}"));
                }
            });

        for (var i = 0; i < pages.Count; i++)
        {
            if (transcribed.TryGetValue(pages[i].Page, out var replacement))
            {
                pages[i] = replacement;
            }
        }
    }

    private async Task<ParsedPage> TranscribePageAsync(
        string path,
        ParsedPage page,
        IReadOnlyDictionary<int, double> heights,
        string script,
        CancellationToken cancellationToken)
    {
        if (!heights.TryGetValue(page.Page, out var pageHeight))
        {
            pageHeight = 0;
        }

        var fileInfo = new FileInfo(path);
        var dpi = renderer.Options.Dpi;
        var png = await pngCache.GetOrAddAsync(
            cacheKeys.CreatePngKey(fileInfo, page.Page, dpi, crop: null),
            token => renderer.RenderPageAsync(path, page.Page, pageHeight, dpi, crop: null, token),
            cancellationToken);
        var markdown = await vlm.ExtractAsync(png, VlmPrompts.WithScriptHint(VlmPrompts.Page, script), cancellationToken);
        logger.LogInformation("Page {Page} transcribed via VLM.", page.Page);
        return page with { Markdown = markdown, Engine = "vlm", Confidence = 0.5 };
    }
}
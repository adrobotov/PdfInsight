using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Models;
using PdfInsight.Core.Parsing;
using PdfInsight.Core.Rendering;
using PdfInsight.Core.Scoring;
using PdfInsight.Core.Vlm;

namespace PdfInsight.Core.Pipeline;

/// <summary>
/// Repairs pages in hybrid mode: whole scanned pages or individual low-confidence
/// blocks are re-read through the VLM. A repaired block replaces the original one
/// in place (no duplicated text), and the page markdown, confidence and
/// low-confidence list are recomputed afterwards. Page heights come from the
/// extracted pages, so the PDF is not reopened here.
/// </summary>
internal sealed class VlmRepairService(
    PdfRenderer renderer,
    IVlmEngine vlm,
    VlmConcurrencyLimiter vlmLimiter,
    ConfidenceScorer scorer,
    PngCache pngCache,
    CacheKeyFactory cacheKeys,
    IOptions<VlmOptions> vlmOptions,
    IOptions<ScoringOptions> scoringOptions,
    IOptions<PipelineOptions> pipelineOptions,
    ILogger logger)
{
    public async Task RepairAsync(
        string path,
        List<ParsedPage> pages,
        string script,
        IReadOnlyDictionary<int, double> heights,
        IProgress<PipelineProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (!await vlm.IsAvailableAsync(cancellationToken))
        {
            logger.LogWarning("VLM is not available at {BaseUrl}; falling back to the text layer only.",
                vlmOptions.Value.BaseUrl);

            // A scanned page has no text layer to fall back to, so it genuinely failed.
            if (pipelineOptions.Value.SendScannedPagesToVlm)
            {
                for (var i = 0; i < pages.Count; i++)
                {
                    if (pages[i].Kind == PageKind.Scanned)
                    {
                        pages[i] = pages[i] with { Error = $"VLM unavailable at {vlmOptions.Value.BaseUrl}" };
                    }
                }
            }

            return;
        }

        var targets = pages
            .Where(page =>
                (pipelineOptions.Value.SendScannedPagesToVlm && page.Kind == PageKind.Scanned) ||
                page.LowConfidenceBlocks.Count > 0)
            .ToList();

        if (targets.Count == 0)
        {
            return;
        }

        // Create budget tracker for this document
        var budget = new VlmCallBudget(pipelineOptions.Value.MaxVlmCallsPerDocument);
        var repaired = new ConcurrentDictionary<int, ParsedPage>();
        var done = 0;
        progress?.Report(new PipelineProgress(0, targets.Count, $"Repairing {targets.Count} pages"));

        await Parallel.ForEachAsync(
            targets,
            new ParallelOptions { MaxDegreeOfParallelism = pipelineOptions.Value.MaxParallelVlm, CancellationToken = cancellationToken },
            async (page, token) =>
            {
                // Check budget before making VLM call
                if (!budget.TryReserve())
                {
                    logger.LogWarning("VLM call budget exhausted for page {Page}; skipping repair.", page.Page);
                    return;
                }

                await vlmLimiter.AcquireAsync(token);
                try
                {
                    repaired[page.Page] = await RepairPageAsync(path, page, heights, script, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "VLM repair failed for page {Page}; keeping the text-layer result.", page.Page);

                    // A scanned page has no usable text layer, so the failure is real;
                    // a text page keeps its fallback and is not reported as failed.
                    if (page.Kind == PageKind.Scanned)
                    {
                        repaired[page.Page] = page with { Error = ex.Message };
                    }
                }
                finally
                {
                    vlmLimiter.Release();
                    progress?.Report(new PipelineProgress(
                        Interlocked.Increment(ref done), targets.Count, $"Repaired page {page.Page}"));
                }
            });

        for (var i = 0; i < pages.Count; i++)
        {
            if (repaired.TryGetValue(pages[i].Page, out var replacement))
            {
                pages[i] = replacement;
            }
        }
    }

    private async Task<ParsedPage> RepairPageAsync(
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

        if (page.Kind == PageKind.Scanned && pipelineOptions.Value.SendScannedPagesToVlm)
        {
            var png = await pngCache.GetOrAddAsync(
                cacheKeys.CreatePngKey(fileInfo, page.Page, dpi, crop: null),
                token => renderer.RenderPageAsync(path, page.Page, pageHeight, dpi, crop: null, token),
                cancellationToken);
            var markdown = await vlm.ExtractAsync(png, VlmPrompts.WithScriptHint(VlmPrompts.Page, script), cancellationToken);
            logger.LogInformation("Page {Page} repaired via VLM.", page.Page);
            return page with { Markdown = markdown, Engine = "vlm", Confidence = 0.5 };
        }

        // Region-level repair: re-read only the flagged blocks and replace them in place.
        var blocks = page.Blocks.ToList();
        var repairedAny = false;

        foreach (var region in page.LowConfidenceBlocks)
        {
            var index = blocks.FindIndex(block => block.Index == region.BlockIndex);
            if (index < 0)
            {
                continue;
            }

            var crop = new PdfRect(region.Bbox[0], region.Bbox[1], region.Bbox[2], region.Bbox[3]);
            var png = await pngCache.GetOrAddAsync(
                cacheKeys.CreatePngKey(fileInfo, page.Page, dpi, crop),
                token => renderer.RenderPageAsync(path, page.Page, pageHeight, dpi, crop, token),
                cancellationToken);
            var vlmResponse = await vlm.ExtractDetailedAsync(png, VlmPrompts.WithScriptHint(VlmPrompts.Region, script), cancellationToken);
            var text = vlmResponse.Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            var original = blocks[index];
            var rescored = scorer.Score(
                original with { Text = text.Trim(), Confidence = 1.0, Flags = [], DigitRatio = 0 },
                new ScoringContext(OverlapsNeighbor: false, ReadingOrderJump: false));

            // The VLM reading replaces the suspect text; floor the confidence so the
            // repaired block leaves the low-confidence list unless the scorer still
            // flags something serious. When the model returned logprobs and is unsure
            // of its own reading (CORE-15), the block is not promoted above the floor.
            var unsure = vlmResponse.AverageLogprob is double logprob &&
                logprob < vlmOptions.Value.LowLogprobThreshold;
            var blockConfidence = unsure ? rescored.Confidence : Math.Max(rescored.Confidence, 0.85);

            blocks[index] = rescored with { Confidence = blockConfidence };
            repairedAny = true;
        }

        if (!repairedAny)
        {
            return page;
        }

        var renderedMarkdown = MarkdownRenderer.Render(blocks);
        var confidence = blocks.Count == 0 ? 0 : scorer.ComputePageConfidence(blocks);
        var lowConfidence = blocks
            .Where(block => block.Confidence < scoringOptions.Value.LowConfidenceThreshold)
            .Select(block => new LowConfidenceBlock
            {
                BlockIndex = block.Index,
                Bbox = block.Bbox.ToArray(),
                Type = block.Type.ToString(),
                Note = block.Flags.Count == 0 ? "low confidence" : string.Join(", ", block.Flags),
            })
            .ToList();

        return page with
        {
            Markdown = renderedMarkdown,
            Blocks = blocks,
            Confidence = Math.Round(confidence, 3),
            LowConfidenceBlocks = lowConfidence,
            Engine = "vlm",
        };
    }
}

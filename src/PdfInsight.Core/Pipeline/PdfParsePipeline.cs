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

public sealed class PdfParsePipeline(
    PdfTextExtractor extractor,
    PageRouter router,
    ConfidenceScorer scorer,
    PdfRenderer renderer,
    VlmClient vlm,
    IParseCache cache,
    IFileAccessPolicy fileAccessPolicy,
    VlmConcurrencyLimiter vlmLimiter,
    IOptions<ScoringOptions> scoringOptions,
    IOptions<VlmOptions> vlmOptions,
    IOptions<PipelineOptions> pipelineOptions,
    ILogger<PdfParsePipeline> logger)
{
    // Default VLM instructions live in VlmPrompts so they can be tuned and tested
    // without touching the pipeline.
    private const string InstructionPage = VlmPrompts.Page;
    private const string InstructionRegion = VlmPrompts.Region;

    // Rendered region PNGs are handed back to the client, but they are disposable
    // temp files: prune anything older than this so the temp directory stays bounded.
    private static readonly TimeSpan TempPngTtl = TimeSpan.FromHours(24);

    public async Task<ParseResult> ParseAsync(
        string path,
        string mode = "fast",
        string? pages = null,
        CancellationToken cancellationToken = default)
    {
        fileAccessPolicy.Validate(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("PDF file not found.", path);
        }

        if (mode is not ("fast" or "hybrid"))
        {
            throw new ArgumentException($"Unknown mode '{mode}'. Use 'fast' or 'hybrid'.", nameof(mode));
        }

        var fileInfo = new FileInfo(path);
        var cacheKey = new ParseCacheKey(
            fileInfo.FullName,
            fileInfo.LastWriteTimeUtc,
            fileInfo.Length,
            mode,
            pages,
            BuildScoringVariant());

        var cached = await cache.TryReadAsync(cacheKey, cancellationToken);
        if (cached is not null)
        {
            try
            {
                var parsed = System.Text.Json.JsonSerializer.Deserialize<ParseResult>(cached);
                if (parsed is not null)
                {
                    logger.LogDebug("Cache hit for {Path} ({Mode}).", path, mode);
                    return parsed;
                }
            }
            catch (System.Text.Json.JsonException)
            {
                // Corrupted cache entry: fall through, re-parse, and overwrite below.
                logger.LogDebug("Discarding corrupted cache entry for {Path} ({Mode}).", path, mode);
            }
        }

        var (pageCount, extracted, documentInfo) = await Task.Run(
            () =>
            {
                var count = extractor.GetPageCount(path);
                var numbers = PageRangeParser.Parse(pages, count);
                var (_, extractedPages, info) = extractor.Extract(path, numbers);
                return (count, extractedPages, info);
            },
            cancellationToken);

        // Detect the dominant writing system from the text layer and surface it as a
        // language hint; it also steers the VLM prompt during hybrid repair below.
        var script = router.DetectScript(string.Join(' ', extracted.Select(page => page.Text)));
        if (script is not "unknown")
        {
            documentInfo = documentInfo with { Language = script };
        }

        var results = new List<ParsedPage>(extracted.Count);
        foreach (var page in extracted)
        {
            results.Add(BuildPageFromTextLayer(page));
        }

        if (mode == "hybrid" && vlmOptions.Value.Enabled)
        {
            await RepairWithVlmAsync(path, results, script, cancellationToken);
        }

        var sha1 = await ComputeSha1Async(path, cancellationToken);
        var result = new ParseResult
        {
            File = fileInfo.Name,
            Mtime = fileInfo.LastWriteTimeUtc,
            Sha1 = sha1,
            PagesTotal = pageCount,
            Pages = results,
            Summary = BuildSummary(results),
            DocumentInfo = documentInfo,
        };

        var payload = System.Text.Json.JsonSerializer.Serialize(result);
        await cache.WriteAsync(cacheKey, payload, cancellationToken);
        return result;
    }

    /// <summary>Renders one page (or region) and asks the VLM to read it.</summary>
    public async Task<RegionInspection> InspectRegionAsync(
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

        var pageHeight = GetPageHeight(path, pageNumber, cancellationToken);
        var effectiveDpi = dpi ?? renderer.Options.Dpi;
        var png = await renderer.RenderPageAsync(path, pageNumber, pageHeight, effectiveDpi, crop, cancellationToken);

        var effectiveInstruction = string.IsNullOrWhiteSpace(instruction)
            ? (crop is null ? InstructionPage : InstructionRegion)
            : instruction;

        // Respect Vlm:Enabled setting: when disabled, return a clear error instead of calling VLM.
        if (!vlmOptions.Value.Enabled)
        {
            throw new InvalidOperationException("VLM is disabled (Vlm:Enabled=false). inspect_region requires VLM.");
        }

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

        var imagePath = await SavePngAsync(png, cancellationToken);
        return new RegionInspection(
            Path.GetFileName(path),
            pageNumber,
            bbox,
            effectiveDpi,
            $"vlm:{vlmOptions.Value.Model}",
            markdown,
            imagePath);
    }

    /// <summary>
    /// Compares the PDF text layer against the VLM's reading of the same pages,
    /// page by page, and reports how much they agree.
    /// </summary>
    public async Task<DiffResult> DiffEnginesAsync(
        string path,
        string? pages = null,
        int? dpi = null,
        string? instruction = null,
        CancellationToken cancellationToken = default)
    {
        fileAccessPolicy.Validate(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("PDF file not found.", path);
        }

        var fileInfo = new FileInfo(path);
        var effectiveDpi = dpi ?? renderer.Options.Dpi;
        var cacheKey = new ParseCacheKey(
            fileInfo.FullName,
            fileInfo.LastWriteTimeUtc,
            fileInfo.Length,
            "diff",
            pages,
            $"dpi:{effectiveDpi}|{instruction ?? string.Empty}|{BuildScoringVariant()}");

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

        var (pageCount, extracted) = await Task.Run(
            () =>
            {
                var count = extractor.GetPageCount(path);
                var numbers = PageRangeParser.Parse(pages, count);
                return (count, extractor.Extract(path, numbers).Pages);
            },
            cancellationToken);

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

        var heights = GetPageHeights(path, extracted.Select(page => page.Number).ToList(), cancellationToken);
        var script = router.DetectScript(string.Join(' ', extracted.Select(page => page.Text)));
        var effectiveInstruction = VlmPrompts.WithScriptHint(
            string.IsNullOrWhiteSpace(instruction) ? InstructionPage : instruction,
            script);
        var comparisons = new ConcurrentDictionary<int, PageComparison>();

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
            Summary = BuildDiffSummary(ordered),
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
        var png = await renderer.RenderPageAsync(
            path,
            page.Number,
            pageHeight,
            dpi,
            crop: null,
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

    private ParsedPage BuildPageFromTextLayer(ExtractedPage page)
    {
        var kind = router.Classify(page.Text, page.ImageCount);
        var scored = ScoreBlocks(page.Blocks);
        
        // Repair mojibake (CP1251 text read as Latin-1) when the block looks like it.
        var fixedScored = scored.Select(block => new PdfBlock
        {
            Index = block.Index,
            Text = MojibakeRepairer.Repair(block.Text),
            Type = block.Type,
            Bbox = block.Bbox,
            DigitRatio = block.DigitRatio,
            Confidence = block.Confidence,
            Flags = block.Flags
        }).ToList();
        
        var markdown = kind == PageKind.Scanned
            ? string.Empty
            : MarkdownRenderer.Render(fixedScored);

        var confidence = fixedScored.Count == 0
            ? 0
            : scorer.ComputePageConfidence(fixedScored);

        var lowConfidence = fixedScored
            .Where(block => block.Confidence < scoringOptions.Value.LowConfidenceThreshold)
            .Select(block => new LowConfidenceBlock
            {
                BlockIndex = block.Index,
                Bbox = block.Bbox.ToArray(),
                Type = block.Type.ToString(),
                Note = block.Flags.Count == 0 ? "low confidence" : string.Join(", ", block.Flags),
            })
            .ToList();

        return new ParsedPage
        {
            Page = page.Number,
            Kind = kind,
            Engine = "text_layer",
            Markdown = markdown,
            Confidence = Math.Round(confidence, 3),
            Blocks = fixedScored,
            LowConfidenceBlocks = lowConfidence,
        };
    }

    private IReadOnlyList<PdfBlock> ScoreBlocks(BlockBuildResult build)
    {
        var blocks = build.Blocks;
        var scored = new List<PdfBlock>(blocks.Count);

        for (var i = 0; i < blocks.Count; i++)
        {
            var overlaps = i > 0 && blocks[i - 1].Bbox.Intersects(blocks[i].Bbox);
            var jump = i > 0 && build.MedianLineHeight > 0 &&
                       blocks[i - 1].Bbox.Bottom - blocks[i].Bbox.Top > 1.5 * build.MedianLineHeight;

            scored.Add(scorer.Score(blocks[i], new ScoringContext(overlaps, jump)));
        }

        return scored;
    }

    private async Task RepairWithVlmAsync(string path, List<ParsedPage> pages, string script, CancellationToken cancellationToken)
    {
        if (!await vlm.IsAvailableAsync(cancellationToken))
        {
            logger.LogWarning("VLM is not available at {BaseUrl}; falling back to the text layer only.",
                vlmOptions.Value.BaseUrl);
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

        var heights = GetPageHeights(path, pages.Select(page => page.Page).ToList(), cancellationToken);
        var repaired = new ConcurrentDictionary<int, ParsedPage>();

        await Parallel.ForEachAsync(
            targets,
            new ParallelOptions { MaxDegreeOfParallelism = pipelineOptions.Value.MaxParallelVlm, CancellationToken = cancellationToken },
            async (page, token) =>
            {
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
                }
                finally
                {
                    vlmLimiter.Release();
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

    private async Task<ParsedPage> RepairPageAsync(string path, ParsedPage page, IReadOnlyDictionary<int, double> heights, string script, CancellationToken cancellationToken)
    {
        if (!heights.TryGetValue(page.Page, out var pageHeight))
        {
            pageHeight = 0;
        }

        if (page.Kind == PageKind.Scanned && pipelineOptions.Value.SendScannedPagesToVlm)
        {
            var png = await renderer.RenderPageAsync(path, page.Page, pageHeight, cancellationToken: cancellationToken);
            var markdown = await vlm.ExtractAsync(png, VlmPrompts.WithScriptHint(InstructionPage, script), cancellationToken);
            logger.LogInformation("Page {Page} repaired via VLM.", page.Page);
            return page with { Markdown = markdown, Engine = "vlm", Confidence = 0.5 };
        }

        // Region-level repair: re-read only the flagged blocks.
        var markdownParts = new List<string>();
        foreach (var region in page.LowConfidenceBlocks)
        {
            var crop = new PdfRect(region.Bbox[0], region.Bbox[1], region.Bbox[2], region.Bbox[3]);
            var png = await renderer.RenderPageAsync(path, page.Page, pageHeight, crop: crop, cancellationToken: cancellationToken);
            markdownParts.Add(await vlm.ExtractAsync(png, VlmPrompts.WithScriptHint(InstructionRegion, script), cancellationToken));
        }

        if (markdownParts.Count == 0)
        {
            return page;
        }

        var combined = string.Join("\n\n", markdownParts);
        return page with
        {
            Markdown = string.IsNullOrWhiteSpace(page.Markdown) ? combined : page.Markdown + "\n\n" + combined,
            Engine = "vlm",
        };
    }

    /// <summary>
    /// Builds a variant string encoding the scoring/DPI/VLM settings that affect parse output.
    /// When any of these change, the cache key changes and stale entries are invalidated.
    /// </summary>
    private string BuildScoringVariant()
    {
        var scoring = scoringOptions.Value;
        var vlm = vlmOptions.Value;
        return $"scoring:{scoring.LowConfidenceThreshold:F2}|{scoring.DigitRatioThreshold:F2}|{scoring.SpecialCharRatioThreshold:F2}|{scoring.FragmentedWordLength:F2}|dpi:{renderer.Options.Dpi}|vlm:{vlm.Enabled}|prompt:{VlmPrompts.SchemaVersion}";
    }

    private double GetPageHeight(string path, int pageNumber, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // PdfPig does not close a caller-supplied stream, so own it explicitly:
        // leaving it open keeps the PDF locked on Windows.
        using var stream = File.OpenRead(path);
        using var document = UglyToad.PdfPig.PdfDocument.Open(stream);
        return document.GetPage(pageNumber).Height;
    }

    private IReadOnlyDictionary<int, double> GetPageHeights(string path, IReadOnlyList<int> pageNumbers, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var stream = File.OpenRead(path);
        using var document = UglyToad.PdfPig.PdfDocument.Open(stream);
        var heights = new Dictionary<int, double>();
        foreach (var number in pageNumbers)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (number >= 1 && number <= document.NumberOfPages)
            {
                heights[number] = document.GetPage(number).Height;
            }
        }

        return heights;
    }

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

    private static async Task<string?> SavePngAsync(byte[] png, CancellationToken cancellationToken)
    {
        try
        {
            var directory = Path.Combine(Path.GetTempPath(), "pdfinsight-regions");
            Directory.CreateDirectory(directory);
            PruneOldPngs(directory);
            var file = Path.Combine(directory, $"region-{Guid.NewGuid():N}.png");
            await File.WriteAllBytesAsync(file, png, cancellationToken);
            return file;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private static void PruneOldPngs(string directory)
    {
        var cutoff = DateTime.UtcNow - TempPngTtl;
        try
        {
            foreach (var file in new DirectoryInfo(directory).EnumerateFiles("region-*.png"))
            {
                if (file.LastWriteTimeUtc < cutoff)
                {
                    TryDeleteFile(file);
                }
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup; a stale temp file must not fail the request.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDeleteFile(FileInfo file)
    {
        try
        {
            file.Delete();
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static DiffSummary BuildDiffSummary(IReadOnlyList<PageComparison> pages)
    {
        var compared = pages.Where(page => page.Error is null).ToList();
        var agree = compared.Count(page => page.Verdict == "agree");
        var partial = compared.Count(page => page.Verdict == "partial");
        var disagree = compared.Count(page => page.Verdict is "disagree" or "vlm_only" or "text_only");
        var failed = pages.Count - compared.Count;
        var mean = compared.Count == 0 ? 0 : Math.Round(compared.Average(page => page.Similarity), 3);

        return new DiffSummary
        {
            PagesCompared = compared.Count,
            PagesAgree = agree,
            PagesPartial = partial,
            PagesDisagree = disagree,
            PagesFailed = failed,
            MeanSimilarity = mean,
        };
    }

    private static ParseSummary BuildSummary(IReadOnlyList<ParsedPage> pages)
    {
        var ok = 0;
        var repaired = 0;
        var failed = 0;

        foreach (var page in pages)
        {
            if (page.Error is not null)
            {
                failed++;
            }
            else if (page.Engine == "vlm")
            {
                repaired++;
            }
            else
            {
                ok++;
            }
        }

        return new ParseSummary { PagesOk = ok, PagesRepaired = repaired, PagesFailed = failed };
    }
}
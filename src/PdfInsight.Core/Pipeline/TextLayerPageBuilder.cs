using Microsoft.Extensions.Options;
using PdfInsight.Core.Models;
using PdfInsight.Core.Parsing;
using PdfInsight.Core.Routing;
using PdfInsight.Core.Scoring;

namespace PdfInsight.Core.Pipeline;

/// <summary>
/// Turns one extracted page into a scored <see cref="ParsedPage"/>: mojibake repair,
/// block scoring, markdown rendering and low-confidence marking.
/// </summary>
internal sealed class TextLayerPageBuilder(
    PageRouter router,
    ConfidenceScorer scorer,
    IOptions<ScoringOptions> scoringOptions)
{
    public ParsedPage Build(ExtractedPage page)
    {
        var kind = router.Classify(page.Text, page.ImageCount);

        // Repair mojibake (CP1251 text read as Latin-1) before scoring: the digit,
        // special-char and fragmentation heuristics must run on the repaired text,
        // otherwise repaired Cyrillic blocks keep stale flags/confidence and may be
        // needlessly routed to the VLM or reported as low-confidence.
        var repairedBlocks = page.Blocks.Blocks
            .Select(block => block with { Text = MojibakeRepairer.Repair(block.Text) })
            .ToList();
        var scored = ScoreBlocks(page.Blocks with { Blocks = repairedBlocks });

        var markdown = kind == PageKind.Scanned
            ? string.Empty
            : MarkdownRenderer.Render(scored);

        var confidence = scored.Count == 0
            ? 0
            : scorer.ComputePageConfidence(scored);

        var lowConfidence = scored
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
            Blocks = scored,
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
}

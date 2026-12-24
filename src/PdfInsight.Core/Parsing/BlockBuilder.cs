using PdfInsight.Core.Models;

namespace PdfInsight.Core.Parsing;

/// <summary>
/// Groups loose words into lines, then lines into blocks, using geometry only
/// (no dictionary). Reading order is top-to-bottom, left-to-right; two-column
/// regions are read column by column. Running headers, footers and footnotes
/// are marked with their own block types when the page height is known.
/// </summary>
public static class BlockBuilder
{
    // Consecutive lines merge into one block while the vertical gap stays
    // below this multiple of the median line height.
    private const double BlockGapFactor = 1.6;

    public static BlockBuildResult Build(IReadOnlyList<WordInfo> words, double pageHeight = 0)
    {
        if (words.Count == 0)
        {
            return new BlockBuildResult([], 0, 0);
        }

        var lines = LineGrouper.OrderForReading(words);
        var medianLineHeight = Median(lines.Select(l => l.Height));
        var medianFontSize = Median(words.Select(w => w.FontSize).Where(f => f > 0));

        var blocks = new List<PdfBlock>();
        var index = 0;
        PdfBlock? current = null;
        var currentBottom = double.NaN;

        foreach (var line in lines)
        {
            var isHeading = IsHeading(line, medianFontSize);

            if (current is not null && !isHeading &&
                line.Top <= currentBottom &&
                currentBottom - line.Top <= BlockGapFactor * medianLineHeight)
            {
                // Extend the current block. A line that sits above the previous one
                // starts a new column, never joins it.
                current = Merge(current, line);
            }
            else
            {
                if (current is not null)
                {
                    blocks.Add(Finalise(current, index++));
                }

                current = StartBlock(line, isHeading ? BlockType.Heading : BlockType.Paragraph);
            }

            currentBottom = line.Bottom;
        }

        if (current is not null)
        {
            blocks.Add(Finalise(current, index));
        }

        if (pageHeight > 0)
        {
            blocks = ClassifyFurniture(blocks, words, pageHeight, medianFontSize);
        }

        return new BlockBuildResult(blocks, medianLineHeight, medianFontSize);
    }

    /// <summary>
    /// Marks running headers, footers and footnotes by their position on the page
    /// and font size relative to the body text. Headings and tables are left alone.
    /// </summary>
    private static List<PdfBlock> ClassifyFurniture(
        List<PdfBlock> blocks,
        IReadOnlyList<WordInfo> words,
        double pageHeight,
        double medianFontSize)
    {
        var result = new List<PdfBlock>(blocks.Count);
        foreach (var block in blocks)
        {
            if (block.Type is not (BlockType.Paragraph or BlockType.Heading))
            {
                result.Add(block);
                continue;
            }

            var wordCount = block.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            var blockWords = words
                .Where(w => w.X + w.Width / 2 >= block.Bbox.Left && w.X + w.Width / 2 <= block.Bbox.Right &&
                            w.Y + w.Height / 2 >= block.Bbox.Bottom && w.Y + w.Height / 2 <= block.Bbox.Top)
                .ToList();
            var avgFont = blockWords.Count == 0 ? medianFontSize : blockWords.Average(w => w.FontSize);

            if (block.Type == BlockType.Paragraph &&
                block.Bbox.Top >= pageHeight * 0.92 &&
                wordCount <= 12)
            {
                result.Add(block with { Type = BlockType.Header });
            }
            else if (block.Type == BlockType.Paragraph &&
                     block.Bbox.Bottom <= pageHeight * 0.06 &&
                     wordCount <= 12)
            {
                result.Add(block with { Type = BlockType.Footer });
            }
            else if (block.Type == BlockType.Paragraph &&
                     block.Bbox.Top <= pageHeight * 0.16 &&
                     avgFont > 0 &&
                     avgFont < medianFontSize * 0.85)
            {
                result.Add(block with { Type = BlockType.Footnote });
            }
            else
            {
                result.Add(block);
            }
        }

        return result;
    }

    private static bool IsHeading(TextLine line, double medianFontSize) =>
        medianFontSize > 0 &&
        line.AvgFontSize >= 1.25 * medianFontSize &&
        line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 12;

    private static PdfBlock StartBlock(TextLine line, BlockType type) => new()
    {
        Index = 0,
        Text = line.Text,
        Type = type,
        Bbox = line.Bbox,
        DigitRatio = 0,
    };

    private static PdfBlock Merge(PdfBlock block, TextLine line)
    {
        var bbox = PdfRect.Union(block.Bbox, line.Bbox);
        var text = block.Text + " " + line.Text;
        return block with { Text = text, Bbox = bbox };
    }

    private static PdfBlock Finalise(PdfBlock block, int index) => block with { Index = index };

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        if (sorted.Count == 0)
        {
            return 0;
        }

        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 0 ? (sorted[mid - 1] + sorted[mid]) / 2 : sorted[mid];
    }
}
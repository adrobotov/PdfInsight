using PdfInsight.Core.Models;

namespace PdfInsight.Core.Parsing;

/// <summary>
/// Groups loose words into lines, then lines into blocks, using geometry only
/// (no dictionary). Reading order is top-to-bottom, left-to-right. Lines are
/// detected by shared baseline, which is stable for glyphs with ascenders and
/// descenders alike.
/// </summary>
public static class BlockBuilder
{
    // A word joins the current line when its baseline is within this fraction
    // of the line height from the line's baseline.
    private const double BaselineTolerance = 0.35;

    // Consecutive lines merge into one block while the vertical gap stays
    // below this multiple of the median line height.
    private const double BlockGapFactor = 1.6;

    public static BlockBuildResult Build(IReadOnlyList<WordInfo> words)
    {
        if (words.Count == 0)
        {
            return new BlockBuildResult([], 0, 0);
        }

        var lines = GroupIntoLines(words);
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
                currentBottom - line.Top <= BlockGapFactor * medianLineHeight)
            {
                // Extend the current block.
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

        return new BlockBuildResult(blocks, medianLineHeight, medianFontSize);
    }

    private static List<Line> GroupIntoLines(IReadOnlyList<WordInfo> words)
    {
        var ordered = words
            .OrderByDescending(w => w.BaselineY)
            .ThenBy(w => w.X)
            .ToList();

        var lines = new List<Line>();
        foreach (var word in ordered)
        {
            var target = lines.Count == 0 ? null : lines[^1];
            if (target is not null &&
                Math.Abs(word.BaselineY - target.BaselineY) <= BaselineTolerance * Math.Max(target.Height, word.Height))
            {
                target.Add(word);
            }
            else
            {
                var line = new Line();
                line.Add(word);
                lines.Add(line);
            }
        }

        return lines;
    }

    private static bool IsHeading(Line line, double medianFontSize) =>
        medianFontSize > 0 &&
        line.AvgFontSize >= 1.25 * medianFontSize &&
        line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 12;

    private static PdfBlock StartBlock(Line line, BlockType type) => new()
    {
        Index = 0,
        Text = line.Text,
        Type = type,
        Bbox = line.Bbox,
        DigitRatio = 0,
    };

    private static PdfBlock Merge(PdfBlock block, Line line)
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

    private sealed class Line
    {
        private readonly List<WordInfo> _words = [];

        public void Add(WordInfo word) => _words.Add(word);

        public string Text => string.Join(' ', _words.Select(w => w.Text));

        public double BaselineY => _words.Count == 0 ? 0 : _words[0].BaselineY;

        public double Height => _words.Count == 0 ? 0 : _words.Max(w => w.Top) - _words.Min(w => w.Bottom);

        public double Bottom => _words.Count == 0 ? 0 : _words.Min(w => w.Bottom);

        public double Top => _words.Count == 0 ? 0 : _words.Max(w => w.Top);

        public double AvgFontSize => _words.Count == 0 ? 0 : _words.Average(w => w.FontSize);

        public PdfRect Bbox
        {
            get
            {
                if (_words.Count == 0)
                {
                    return default;
                }

                var rect = _words
                    .Select(w => new PdfRect(w.X, w.Y, w.Width, w.Height))
                    .Aggregate((a, b) => PdfRect.Union(a, b));
                return rect;
            }
        }
    }
}
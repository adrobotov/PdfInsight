using PdfInsight.Core.Models;

namespace PdfInsight.Core.Parsing;

/// <summary>
/// A group of words sharing one baseline. Lines are detected by shared baseline,
/// which is stable for glyphs with ascenders and descenders alike.
/// </summary>
public sealed class TextLine
{
    private readonly List<WordInfo> _words = [];

    public IReadOnlyList<WordInfo> Words => _words;

    public int WordCount => _words.Count;

    public void Add(WordInfo word) => _words.Add(word);

    public string Text => string.Join(' ', _words.Select(w => w.Text));

    public double BaselineY => _words.Count == 0 ? 0 : _words[0].BaselineY;

    public double Height => _words.Count == 0 ? 0 : _words.Max(w => w.Top) - _words.Min(w => w.Bottom);

    public double Bottom => _words.Count == 0 ? 0 : _words.Min(w => w.Bottom);

    public double Top => _words.Count == 0 ? 0 : _words.Max(w => w.Top);

    public double MinX => _words.Count == 0 ? 0 : _words.Min(w => w.X);

    public double MaxX => _words.Count == 0 ? 0 : _words.Max(w => w.Right);

    public double Width => MaxX - MinX;

    public double AvgFontSize => _words.Count == 0 ? 0 : _words.Average(w => w.FontSize);

    /// <summary>True when the line spans both columns of a two-column layout.</summary>
    public bool Spanning { get; set; }

    public PdfRect Bbox
    {
        get
        {
            if (_words.Count == 0)
            {
                return default;
            }

            return _words
                .Select(w => new PdfRect(w.X, w.Y, w.Width, w.Height))
                .Aggregate((a, b) => PdfRect.Union(a, b));
        }
    }
}

/// <summary>
/// Single place where loose words are grouped into lines, shared by the block
/// builder and the table detector. Also detects two-column layouts and returns
/// lines in reading order (left column top-to-bottom, then right column).
/// </summary>
public static class LineGrouper
{
    // A word joins the current line when its baseline is within this fraction
    // of the line height from the line's baseline.
    private const double BaselineTolerance = 0.35;

    // Minimum width of an empty vertical corridor to treat it as a column gap.
    private const double MinColumnGap = 12;

    // The corridor must be wider than this multiple of the median font size.
    private const double ColumnGapFontFactor = 1.5;

    // Fewer lines than this cannot prove a two-column layout.
    private const int MinLinesForColumns = 4;

    public static List<TextLine> GroupIntoLines(IReadOnlyList<WordInfo> words)
    {
        var ordered = words
            .OrderByDescending(w => w.BaselineY)
            .ThenBy(w => w.X)
            .ToList();

        var lines = new List<TextLine>();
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
                var line = new TextLine();
                line.Add(word);
                lines.Add(line);
            }
        }

        return lines;
    }

    /// <summary>
    /// Groups words into lines and returns them in reading order. For a two-column
    /// layout the lines of the left column are emitted before the lines of the right
    /// one; full-width lines (headings, spanning paragraphs) stay in place.
    /// </summary>
    public static List<TextLine> OrderForReading(IReadOnlyList<WordInfo> words)
    {
        var lines = GroupIntoLines(words);
        if (lines.Count < MinLinesForColumns)
        {
            return lines;
        }

        var (split, gapThreshold) = FindColumnSplit(lines);
        if (split is null)
        {
            return lines;
        }

        var left = new List<TextLine>();
        var right = new List<TextLine>();
        var spanningCount = 0;

        foreach (var line in lines)
        {
            var leftWords = new List<WordInfo>();
            var rightWords = new List<WordInfo>();
            foreach (var word in line.Words)
            {
                if (word.X + word.Width / 2 < split.Value)
                {
                    leftWords.Add(word);
                }
                else
                {
                    rightWords.Add(word);
                }
            }

            if (leftWords.Count > 0 && rightWords.Count > 0 && !HasColumnGap(line, split.Value, gapThreshold))
            {
                // The line crosses the corridor without a gap: it is full-width.
                spanningCount++;
                line.Spanning = true;
            }
        }

        if (spanningCount > lines.Count / 3)
        {
            // Too many full-width lines: this is not a clean two-column layout.
            return lines;
        }

        var result = new List<TextLine>(lines.Count);
        foreach (var line in lines)
        {
            if (line.Spanning)
            {
                FlushColumns(result, left, right);
                result.Add(line);
                continue;
            }

            if (line.MaxX <= split.Value || line.Words.All(w => w.X + w.Width / 2 < split.Value))
            {
                left.Add(line);
            }
            else if (line.MinX >= split.Value || line.Words.All(w => w.X + w.Width / 2 >= split.Value))
            {
                right.Add(line);
            }
            else
            {
                // Mixed line without a full-width gap: split it at the corridor.
                var leftLine = new TextLine();
                var rightLine = new TextLine();
                foreach (var word in line.Words.OrderBy(w => w.X))
                {
                    if (word.X + word.Width / 2 < split.Value)
                    {
                        leftLine.Add(word);
                    }
                    else
                    {
                        rightLine.Add(word);
                    }
                }

                if (leftLine.WordCount > 0)
                {
                    left.Add(leftLine);
                }

                if (rightLine.WordCount > 0)
                {
                    right.Add(rightLine);
                }
            }
        }

        FlushColumns(result, left, right);
        return result;
    }

    private static void FlushColumns(List<TextLine> result, List<TextLine> left, List<TextLine> right)
    {
        result.AddRange(left);
        result.AddRange(right);
        left.Clear();
        right.Clear();
    }

    private static bool HasColumnGap(TextLine line, double split, double gapThreshold)
    {
        var ordered = line.Words.OrderBy(w => w.X).ToList();
        var maxRight = double.NegativeInfinity;
        foreach (var word in ordered)
        {
            if (word.X - maxRight >= gapThreshold && maxRight <= split && word.X >= split)
            {
                return true;
            }

            maxRight = Math.Max(maxRight, word.Right);
        }

        return false;
    }

    /// <summary>
    /// Finds an empty vertical corridor that separates two text columns. Returns the
    /// corridor centre, or null when the page does not look like two columns.
    /// </summary>
    private static (double? Split, double GapThreshold) FindColumnSplit(List<TextLine> lines)
    {
        var minX = lines.Min(l => l.MinX);
        var maxX = lines.Max(l => l.MaxX);
        var width = maxX - minX;
        var fontSizes = lines.SelectMany(l => l.Words).Select(w => w.FontSize).Where(f => f > 0).ToList();
        var medianFontSize = Median(fontSizes);
        var gapThreshold = Math.Max(MinColumnGap, ColumnGapFontFactor * (medianFontSize > 0 ? medianFontSize : 10));

        if (width < 2 * gapThreshold)
        {
            return (null, gapThreshold);
        }

        // A corridor may be crossed by a few full-width lines (a heading, a footer),
        // so a column split is a band with at most a small number of crossing lines.
        var maxCrossing = Math.Max(1, lines.Count / 4);
        var bestStart = double.NaN;
        var bestEnd = double.NaN;
        var bestScore = double.MaxValue;
        var center = minX + width / 2;

        var step = 1.0;
        var runStart = double.NaN;
        for (var x = minX; x <= maxX + step; x += step)
        {
            var crossing = x > maxX ? int.MaxValue : CountCrossingLines(lines, x);
            if (crossing <= maxCrossing)
            {
                if (double.IsNaN(runStart))
                {
                    runStart = x;
                }
            }
            else if (!double.IsNaN(runStart))
            {
                Consider(runStart, x - step);
                runStart = double.NaN;
            }
        }

        if (double.IsNaN(bestStart))
        {
            return (null, gapThreshold);
        }

        // The corridor must be inside the page, not in its outer margins.
        var split = (bestStart + bestEnd) / 2;
        var linesLeft = lines.Count(l => l.Words.Any(w => w.X + w.Width / 2 < split));
        var linesRight = lines.Count(l => l.Words.Any(w => w.X + w.Width / 2 >= split));
        if (linesLeft < 2 || linesRight < 2)
        {
            return (null, gapThreshold);
        }

        return (split, gapThreshold);

        void Consider(double start, double end)
        {
            var bandWidth = end - start;
            if (bandWidth < gapThreshold)
            {
                return;
            }

            var bandCenter = (start + end) / 2;
            var distance = Math.Abs(bandCenter - center);
            if (distance < bestScore)
            {
                bestScore = distance;
                bestStart = start;
                bestEnd = end;
            }
        }
    }

    private static int CountCrossingLines(List<TextLine> lines, double x)
    {
        var count = 0;
        foreach (var line in lines)
        {
            if (line.Words.Any(w => w.X < x && w.Right > x))
            {
                count++;
            }
        }

        return count;
    }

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

using System.Text;
using PdfInsight.Core.Models;

namespace PdfInsight.Core.Parsing;

/// <summary>
/// Detects tables by analyzing word alignment patterns.
/// A table is identified when multiple consecutive lines share similar column boundaries.
/// Detected blocks are rewritten as Markdown tables (columns reconstructed from X alignment).
/// </summary>
public static class TableDetector
{
    /// <summary>
    /// Detects table regions in a list of words and marks them with BlockType.TableGuess.
    /// Blocks that fall inside a detected region get their text rebuilt as a Markdown table.
    /// </summary>
    public static IReadOnlyList<PdfBlock> DetectTables(IReadOnlyList<WordInfo> words, BlockBuildResult buildResult)
    {
        if (words.Count == 0)
        {
            return buildResult.Blocks;
        }

        // Group words into lines first (reuse BlockBuilder logic).
        var lines = GroupIntoLines(words);
        if (lines.Count < 2)
        {
            return buildResult.Blocks;
        }

        // Detect table regions: consecutive lines with aligned columns.
        var tableRegions = FindTableRegions(lines);
        if (tableRegions.Count == 0)
        {
            return buildResult.Blocks;
        }

        // Mark blocks that overlap with table regions and rebuild them as Markdown tables.
        var updatedBlocks = new List<PdfBlock>(buildResult.Blocks);
        for (int i = 0; i < updatedBlocks.Count; i++)
        {
            var block = updatedBlocks[i];
            if (!IsInTableRegion(block.Bbox, tableRegions))
            {
                continue;
            }

            // Rebuild the block text as a Markdown table from the words inside its bbox.
            var blockWords = words
                .Where(w => IsInside(w, block.Bbox))
                .ToList();
            var blockLines = GroupIntoLines(blockWords);
            var markdown = BuildMarkdownTable(blockLines);

            updatedBlocks[i] = string.IsNullOrWhiteSpace(markdown)
                ? block with { Type = BlockType.TableGuess }
                : block with { Type = BlockType.TableGuess, Text = markdown };
        }

        return updatedBlocks;
    }

    /// <summary>
    /// Rebuilds a set of aligned lines as a Markdown table. Columns are recovered by
    /// clustering word X-positions across all lines; the first line becomes the header.
    /// Returns an empty string when there is nothing to render.
    /// </summary>
    private static string BuildMarkdownTable(List<Line> lines)
    {
        if (lines.Count == 0)
        {
            return string.Empty;
        }

        var allWords = lines.SelectMany(l => l.GetWords()).ToList();
        if (allWords.Count == 0)
        {
            return string.Empty;
        }

        // Cluster words into columns by X position. A new column starts when the gap
        // from the previous column's right edge exceeds this threshold (PDF points).
        const double columnGapThreshold = 12;

        var ordered = allWords.OrderBy(w => w.X).ToList();
        var columns = new List<List<WordInfo>>();
        var current = new List<WordInfo>();
        var currentRight = double.NegativeInfinity;
        foreach (var word in ordered)
        {
            if (current.Count > 0 && word.X - currentRight > columnGapThreshold)
            {
                columns.Add(current);
                current = [];
                currentRight = double.NegativeInfinity;
            }

            current.Add(word);
            currentRight = Math.Max(currentRight, word.Right);
        }

        if (current.Count > 0)
        {
            columns.Add(current);
        }

        // Pre-compute each column's centre X for assigning words to columns.
        var columnCentres = columns
            .Select(col => col.Average(w => w.X + w.Width / 2))
            .ToList();

        // Distribute each line's words into columns, joining multi-word cells.
        var rows = new List<string[]>();
        foreach (var line in lines)
        {
            var cells = new string[columnCentres.Count];
            foreach (var word in line.GetWords())
            {
                var centreX = word.X + word.Width / 2;
                var best = 0;
                var bestDist = double.MaxValue;
                for (var c = 0; c < columnCentres.Count; c++)
                {
                    var dist = Math.Abs(centreX - columnCentres[c]);
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        best = c;
                    }
                }

                cells[best] = cells[best] is null ? word.Text : cells[best] + " " + word.Text;
            }

            rows.Add(cells.Select(c => c ?? string.Empty).ToArray());
        }

        var builder = new StringBuilder();
        var columnCount = columns.Count;

        // Header row (first line) + separator.
        builder.Append('|');
        foreach (var cell in rows[0])
        {
            builder.Append(' ').Append(cell).Append(" |");
        }

        builder.AppendLine();
        builder.Append('|');
        for (var i = 0; i < columnCount; i++)
        {
            builder.Append(" --- |");
        }

        builder.AppendLine();

        // Body rows.
        for (var r = 1; r < rows.Count; r++)
        {
            builder.Append('|');
            foreach (var cell in rows[r])
            {
                builder.Append(' ').Append(cell).Append(" |");
            }

            builder.AppendLine();
        }

        return builder.ToString().TrimEnd();
    }

    private static bool IsInside(WordInfo word, PdfRect rect)
    {
        var centerX = word.X + word.Width / 2;
        var centerY = word.Y + word.Height / 2;
        return centerX >= rect.X && centerX <= rect.X + rect.Width &&
               centerY >= rect.Y && centerY <= rect.Y + rect.Height;
    }

    private static List<Line> GroupIntoLines(IReadOnlyList<WordInfo> words)
    {
        const double baselineTolerance = 0.35;
        
        var ordered = words
            .OrderByDescending(w => w.BaselineY)
            .ThenBy(w => w.X)
            .ToList();

        var lines = new List<Line>();
        foreach (var word in ordered)
        {
            var target = lines.Count == 0 ? null : lines[^1];
            if (target is not null &&
                Math.Abs(word.BaselineY - BaselineY(target)) <= baselineTolerance * Math.Max(Height(target), word.Height))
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

    private static List<PdfRect> FindTableRegions(List<Line> lines)
    {
        var regions = new List<PdfRect>();
        var currentRegion = new List<Line>();

        foreach (var line in lines)
        {
            if (LooksLikeTableRow(line))
            {
                currentRegion.Add(line);
            }
            else
            {
                if (currentRegion.Count >= 3) // At least 3 rows to be a table.
                {
                    regions.Add(ComputeRegionBounds(currentRegion));
                }
                currentRegion.Clear();
            }
        }

        // Don't forget the last region.
        if (currentRegion.Count >= 3)
        {
            regions.Add(ComputeRegionBounds(currentRegion));
        }

        return regions;
    }

    private static bool LooksLikeTableRow(Line line)
    {
        if (line.WordCount < 3)
        {
            return false;
        }

        // Check if words have regular spacing (columns).
        var words = line.GetWords();
        var gaps = new List<double>();
        for (int i = 1; i < words.Count; i++)
        {
            var gap = words[i].X - (words[i - 1].X + words[i - 1].Width);
            gaps.Add(gap);
        }

        if (gaps.Count == 0)
        {
            return false;
        }

        // Check gap consistency (coefficient of variation < 0.5).
        var meanGap = gaps.Average();
        if (meanGap <= 0)
        {
            return false;
        }

        var variance = gaps.Sum(g => (g - meanGap) * (g - meanGap)) / gaps.Count;
        var stdDev = Math.Sqrt(variance);
        var cv = stdDev / meanGap;

        return cv < 0.5; // Regular spacing indicates table structure.
    }

    private static double BaselineY(Line line)
    {
        var words = line.GetWords();
        return words.Count == 0 ? 0 : words[0].BaselineY;
    }

    private static double Height(Line line)
    {
        var words = line.GetWords();
        return words.Count == 0 ? 0 : words.Max(w => w.Top) - words.Min(w => w.Bottom);
    }

    private static PdfRect ComputeRegionBounds(List<Line> lines)
    {
        if (lines.Count == 0)
        {
            return default;
        }

        var rects = lines.Select(l => l.Bbox).ToList();
        return rects.Aggregate((a, b) => PdfRect.Union(a, b));
    }

    private static bool IsInTableRegion(PdfRect blockRect, List<PdfRect> tableRegions)
    {
        // Check if block center is inside any table region.
        var centerX = blockRect.X + blockRect.Width / 2;
        var centerY = blockRect.Y + blockRect.Height / 2;

        return tableRegions.Any(region =>
            centerX >= region.X && centerX <= region.X + region.Width &&
            centerY >= region.Y && centerY <= region.Y + region.Height);
    }

    private sealed class Line
    {
        private readonly List<WordInfo> _words = [];

        public void Add(WordInfo word) => _words.Add(word);

        public IReadOnlyList<WordInfo> GetWords() => _words;

        public int WordCount => _words.Count;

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
}
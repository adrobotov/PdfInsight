using PdfInsight.Core.Models;

namespace PdfInsight.Core.Parsing;

/// <summary>
/// Detects tables by analyzing word alignment patterns.
/// A table is identified when multiple consecutive lines share similar column boundaries.
/// </summary>
public static class TableDetector
{
    /// <summary>
    /// Detects table regions in a list of words and marks them with BlockType.TableGuess.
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

        // Mark blocks that overlap with table regions.
        var updatedBlocks = new List<PdfBlock>(buildResult.Blocks);
        for (int i = 0; i < updatedBlocks.Count; i++)
        {
            var block = updatedBlocks[i];
            if (IsInTableRegion(block.Bbox, tableRegions))
            {
                updatedBlocks[i] = block with { Type = BlockType.TableGuess };
            }
        }

        return updatedBlocks;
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
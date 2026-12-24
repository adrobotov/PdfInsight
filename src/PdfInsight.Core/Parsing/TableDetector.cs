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
    /// <summary>Minimum gap (PDF points) between words to treat them as separate columns.</summary>
    private const double ColumnGapThreshold = 12;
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

        // Group words into lines first (shared with the block builder).
        var lines = LineGrouper.GroupIntoLines(words);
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

        // Assign each block to the first table region that contains its centre.
        // The reading-order pass may split one table column-wise into several
        // blocks, so the region is rebuilt as a single Markdown table from all
        // its words; the extra blocks inside the region are cleared to avoid duplicates.
        var updatedBlocks = new List<PdfBlock>(buildResult.Blocks);
        var regionOwner = new int[tableRegions.Count];
        Array.Fill(regionOwner, -1);

        for (var i = 0; i < updatedBlocks.Count; i++)
        {
            for (var r = 0; r < tableRegions.Count; r++)
            {
                if (regionOwner[r] != -1)
                {
                    continue;
                }

                if (IsInTableRegion(updatedBlocks[i].Bbox, [tableRegions[r]]))
                {
                    regionOwner[r] = i;
                    break;
                }
            }
        }

        for (var r = 0; r < tableRegions.Count; r++)
        {
            var owner = regionOwner[r];
            if (owner == -1)
            {
                continue;
            }

            var regionWords = words.Where(w => IsInside(w, tableRegions[r])).ToList();
            var regionLines = LineGrouper.GroupIntoLines(regionWords);
            var markdown = BuildMarkdownTable(regionLines);

            updatedBlocks[owner] = string.IsNullOrWhiteSpace(markdown)
                ? updatedBlocks[owner] with { Type = BlockType.TableGuess }
                : updatedBlocks[owner] with { Type = BlockType.TableGuess, Text = markdown };

            for (var i = 0; i < updatedBlocks.Count; i++)
            {
                if (i == owner || updatedBlocks[i].Type is not (BlockType.Paragraph or BlockType.Heading))
                {
                    continue;
                }

                if (IsInTableRegion(updatedBlocks[i].Bbox, [tableRegions[r]]))
                {
                    updatedBlocks[i] = updatedBlocks[i] with { Text = string.Empty };
                }
            }
        }

        return updatedBlocks;
    }

    /// <summary>
    /// Rebuilds a set of aligned lines as a Markdown table. Columns are recovered by
    /// clustering word X-positions across all lines; the first line becomes the header.
    /// Returns an empty string when there is nothing to render.
    /// </summary>
    private static string BuildMarkdownTable(List<TextLine> lines)
    {
        if (lines.Count == 0)
        {
            return string.Empty;
        }

        var allWords = lines.SelectMany(l => l.Words).ToList();
        if (allWords.Count == 0)
        {
            return string.Empty;
        }

        // Cluster words into columns by X position. A new column starts when the gap
        // from the previous column's right edge exceeds this threshold (PDF points).
        const double columnGapThreshold = ColumnGapThreshold;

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
            foreach (var word in line.Words)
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

    private static List<PdfRect> FindTableRegions(List<TextLine> lines)
    {
        var regions = new List<PdfRect>();
        var currentRegion = new List<TextLine>();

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

    private static bool LooksLikeTableRow(TextLine line)
    {
        if (line.WordCount < 2)
        {
            return false;
        }

        var words = line.Words;

        // A two-word line can only be a table row when the words are clearly
        // separated into two columns; a plain "Hello world" line stays prose.
        if (words.Count == 2)
        {
            var columnGap = words[1].X - (words[0].X + words[0].Width);
            var fontSize = Math.Max(words[0].FontSize, words[1].FontSize);
            return columnGap >= Math.Max(24, 3 * fontSize);
        }

        // Check if words have regular spacing (columns).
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

        // Regular spacing alone is not enough: prose lines have evenly spaced
        // words too. At least one gap must be wide enough to be a column,
        // using the same threshold as the column clustering in BuildMarkdownTable.
        return cv < 0.5 && gaps.Max() >= ColumnGapThreshold;
    }

    private static PdfRect ComputeRegionBounds(List<TextLine> lines)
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
}
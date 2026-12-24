namespace PdfInsight.Core.Models;

/// <summary>
/// A rectangle in PDF user-space points with origin at the page's bottom-left corner
/// (the same coordinate system PdfPig reports for <c>BoundingBox</c>).
/// </summary>
public readonly record struct PdfRect(double X, double Y, double Width, double Height)
{
    public double Left => X;
    public double Bottom => Y;
    public double Right => X + Width;
    public double Top => Y + Height;

    public static PdfRect Union(PdfRect a, PdfRect b)
    {
        var left = Math.Min(a.Left, b.Left);
        var bottom = Math.Min(a.Bottom, b.Bottom);
        var right = Math.Max(a.Right, b.Right);
        var top = Math.Max(a.Top, b.Top);
        return new PdfRect(left, bottom, right - left, top - bottom);
    }

    public bool Intersects(PdfRect other) =>
        Left < other.Right && Right > other.Left &&
        Bottom < other.Top && Top > other.Bottom;

    /// <summary>Serialises as <c>[x, y, w, h]</c> for the MCP JSON contract.</summary>
    public double[] ToArray() => [X, Y, Width, Height];
}

/// <summary>A single text block extracted from a page, with a confidence score.</summary>
public sealed record PdfBlock
{
    public required int Index { get; init; }
    public required string Text { get; init; }
    public required BlockType Type { get; init; }
    public required PdfRect Bbox { get; init; }

    /// <summary>Fraction of characters that are digits (0..1).</summary>
    public double DigitRatio { get; init; }

    /// <summary>Heuristic confidence in 0..1; lower means "send to VLM".</summary>
    public double Confidence { get; init; } = 1.0;

    /// <summary>Human-readable reasons the score was reduced.</summary>
    public IReadOnlyList<string> Flags { get; init; } = [];
}

/// <summary>Result of parsing a single page.</summary>
public sealed record ParsedPage
{
    public required int Page { get; init; }
    public required PageKind Kind { get; init; }

    /// <summary>Engine that produced the markdown: "text_layer" or "vlm".</summary>
    public required string Engine { get; init; }

    public required string Markdown { get; init; }
    public required double Confidence { get; init; }
    public IReadOnlyList<PdfBlock> Blocks { get; init; } = [];
    public IReadOnlyList<LowConfidenceBlock> LowConfidenceBlocks { get; init; } = [];
    public string? Error { get; init; }
}

/// <summary>A block flagged for VLM re-check, addressed by page-relative bbox.</summary>
public sealed record LowConfidenceBlock
{
    public required int BlockIndex { get; init; }
    public required double[] Bbox { get; init; }
    public required string Type { get; init; }
    public required string Note { get; init; }
}

/// <summary>Whole-document parse result returned by <c>parse_pdf</c>.</summary>
public sealed record ParseResult
{
    public required string File { get; init; }
    public required DateTimeOffset Mtime { get; init; }
    public string? Sha1 { get; init; }
    public required int PagesTotal { get; init; }
    public IReadOnlyList<ParsedPage> Pages { get; init; } = [];
    public required ParseSummary Summary { get; init; }
    public DocumentInfo? DocumentInfo { get; init; }

    /// <summary>
    /// True when the response was compacted or paginated (see the <c>max_chars</c>
    /// and <c>page_size</c> arguments of <c>parse_pdf</c>): <see cref="Pages"/> or some
    /// page markdown is a subset of the full parse result.
    /// </summary>
    public bool Truncated { get; init; }
}

public sealed record ParseSummary
{
    public int PagesOk { get; init; }
    public int PagesRepaired { get; init; }
    public int PagesFailed { get; init; }

    /// <summary>Total input tokens sent to VLM (when available).</summary>
    public long? VlmInputTokens { get; init; }

    /// <summary>Total output tokens received from VLM (when available).</summary>
    public long? VlmOutputTokens { get; init; }

    /// <summary>Total time spent on VLM calls in milliseconds (when available).</summary>
    public long? VlmTimeMs { get; init; }

    /// <summary>Number of pages that were sent to VLM.</summary>
    public int? VlmPagesProcessed { get; init; }
}

/// <summary>Document-level metadata extracted from PDF metadata and page content.</summary>
public sealed record DocumentInfo
{
    public string? Title { get; init; }
    public string? Author { get; init; }
    public string? Subject { get; init; }
    public string? Keywords { get; init; }
    public string? Creator { get; init; }
    public string? Producer { get; init; }
    public int PagesCount { get; init; }

    /// <summary>Detected language code (e.g. "ru", "en") or null when unknown.</summary>
    public string? Language { get; init; }

    /// <summary>Detected writing system (e.g. "cyrillic", "latin") or null when unknown.</summary>
    public string? Script { get; init; }
}
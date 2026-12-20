namespace PdfInsight.Core.Models;

/// <summary>Result of comparing the text layer against the VLM reading of one page.</summary>
public sealed record PageComparison
{
    public required int Page { get; init; }
    public required PageKind Kind { get; init; }

    /// <summary>Agreement verdict: "agree", "partial", "disagree", "vlm_only" or "error".</summary>
    public required string Verdict { get; init; }

    /// <summary>Token-level similarity in 0..1 (Levenshtein based).</summary>
    public required double Similarity { get; init; }

    public int TextLayerTokens { get; init; }
    public int VlmTokens { get; init; }
    public int TextLayerChars { get; init; }
    public int VlmChars { get; init; }

    /// <summary>Tokens the text layer has but the VLM reading lacks (capped).</summary>
    public IReadOnlyList<string> MissingInVlm { get; init; } = [];

    /// <summary>Tokens the VLM reading has but the text layer lacks (capped).</summary>
    public IReadOnlyList<string> ExtraInVlm { get; init; } = [];

    /// <summary>Similarity could not be computed exactly (input too large); a cheap metric was used.</summary>
    public bool Approximate { get; init; }

    public string? Error { get; init; }
}

/// <summary>Whole-document comparison result returned by <c>diff_engines</c>.</summary>
public sealed record DiffResult
{
    public required string File { get; init; }
    public required DateTimeOffset Mtime { get; init; }
    public required int PagesTotal { get; init; }
    public bool VlmAvailable { get; init; }
    public IReadOnlyList<PageComparison> Pages { get; init; } = [];
    public required DiffSummary Summary { get; init; }
}

public sealed record DiffSummary
{
    public int PagesCompared { get; init; }
    public int PagesAgree { get; init; }
    public int PagesPartial { get; init; }
    public int PagesDisagree { get; init; }
    public int PagesFailed { get; init; }

    /// <summary>Mean similarity over successfully compared pages.</summary>
    public double MeanSimilarity { get; init; }
}
namespace PdfInsight.Core.Scoring;

/// <summary>Tunable thresholds for the heuristic confidence scorer.</summary>
public sealed class ScoringOptions
{
    /// <summary>Below this confidence a block is queued for VLM re-check.</summary>
    public double LowConfidenceThreshold { get; set; } = 0.75;

    /// <summary>Digit share above which a non-numeric block looks like OCR garbage.</summary>
    public double DigitRatioThreshold { get; set; } = 0.35;

    /// <summary>Share of unusual characters above which a block is flagged.</summary>
    public double SpecialCharRatioThreshold { get; set; } = 0.10;

    /// <summary>Average word length below which a block is considered fragmented.</summary>
    public double FragmentedWordLength { get; set; } = 2.5;

    /// <summary>
    /// Share of vowel-less / repeated-character words above which a block is flagged as
    /// garbled (CORE-15). Only applied to non-table blocks.
    /// </summary>
    public double GarbledWordRatioThreshold { get; set; } = 0.4;
}
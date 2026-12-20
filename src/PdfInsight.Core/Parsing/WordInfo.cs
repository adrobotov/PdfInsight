namespace PdfInsight.Core.Parsing;

/// <summary>
/// PDF-library-agnostic word descriptor: PdfPig words are mapped onto this
/// so that block building and scoring stay unit-testable without a PDF file.
/// Coordinates are in PDF points, origin bottom-left. <see cref="BaselineY"/>
/// is the text baseline: it is stable across glyphs with descenders/ascenders,
/// unlike the bbox centre.
/// </summary>
public readonly record struct WordInfo(
    string Text,
    double X,
    double Y,
    double Width,
    double Height,
    double FontSize,
    double BaselineY)
{
    public double CenterY => Y + Height / 2;
    public double Bottom => Y;
    public double Top => Y + Height;
    public double Right => X + Width;
}

/// <summary>Lines grouped into blocks, ready for scoring and markdown rendering.</summary>
public sealed record BlockBuildResult(
    IReadOnlyList<Models.PdfBlock> Blocks,
    double MedianLineHeight,
    double MedianFontSize);
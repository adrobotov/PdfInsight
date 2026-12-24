namespace PdfInsight.Core.Models;

/// <summary>Classification of a PDF page by its content source.</summary>
public enum PageKind
{
    /// <summary>Digital page with a reliable text layer.</summary>
    Text,

    /// <summary>Scanned page: no meaningful text layer, image only.</summary>
    Scanned,

    /// <summary>Text layer mixed with full-page images (hybrid scans, forms).</summary>
    Mixed,
}

/// <summary>Coarse semantic type of a text block.</summary>
public enum BlockType
{
    Paragraph,
    Heading,
    TableGuess,

    /// <summary>Running header at the top edge of the page.</summary>
    Header,

    /// <summary>Running footer / page number at the bottom edge of the page.</summary>
    Footer,

    /// <summary>Small-print footnote at the bottom of the page.</summary>
    Footnote,
}
namespace PdfInsight.Core.Models;

/// <summary>One node of the document outline (bookmarks tree).</summary>
public sealed record OutlineNode
{
    public required string Title { get; init; }
    public int Level { get; init; }

    /// <summary>1-based page number for an in-document destination, or null.</summary>
    public int? Page { get; init; }

    /// <summary>Target URI for an external link bookmark, or null.</summary>
    public string? Uri { get; init; }

    /// <summary>Target file name for an external file bookmark, or null.</summary>
    public string? File { get; init; }

    public IReadOnlyList<OutlineNode> Children { get; init; } = [];
}

/// <summary>A hyperlink annotation on a page.</summary>
public sealed record DocumentLink
{
    public required int Page { get; init; }
    public string? Uri { get; init; }
    public string? Text { get; init; }

    /// <summary>Clickable area as <c>[x, y, w, h]</c> in PDF points.</summary>
    public double[] Bounds { get; init; } = [];
}

/// <summary>A non-link annotation (note, highlight, widget, ...) on a page.</summary>
public sealed record DocumentAnnotation
{
    public required int Page { get; init; }

    /// <summary>Annotation subtype, e.g. "text", "highlight", "widget".</summary>
    public required string Type { get; init; }

    public string? Content { get; init; }
    public string? Name { get; init; }

    /// <summary>Annotation rectangle as <c>[x, y, w, h]</c> in PDF points.</summary>
    public double[] Bounds { get; init; } = [];
}

/// <summary>An image placed on a page.</summary>
public sealed record DocumentImage
{
    public required int Page { get; init; }
    public int WidthInSamples { get; init; }
    public int HeightInSamples { get; init; }

    /// <summary>Placement rectangle as <c>[x, y, w, h]</c> in PDF points.</summary>
    public double[] Bounds { get; init; } = [];
}

/// <summary>Document structure returned by <c>get_document_structure</c>.</summary>
public sealed record DocumentStructure
{
    public required string File { get; init; }
    public required int PagesTotal { get; init; }
    public IReadOnlyList<OutlineNode> Outline { get; init; } = [];
    public IReadOnlyList<DocumentLink> Links { get; init; } = [];
    public IReadOnlyList<DocumentAnnotation> Annotations { get; init; } = [];
    public IReadOnlyList<DocumentImage> Images { get; init; } = [];
}
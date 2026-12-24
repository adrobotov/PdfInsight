using System.Text;

namespace PdfInsight.Tests.Support;

/// <summary>
/// Builds a minimal but structurally valid single-page PDF with one line of
/// ASCII text, so extraction tests do not depend on fixture files.
/// </summary>
public static class MinimalPdfBuilder
{
    public static byte[] Build(string text, int width = 612, int height = 792)
    {
        var escaped = Escape(text);
        var content = $"BT /F1 18 Tf 72 700 Td ({escaped}) Tj ET";
        var contentLength = Encoding.ASCII.GetByteCount(content);

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] " +
            "/Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {contentLength} >>\nstream\n{content}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };

        using var stream = new MemoryStream();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, leaveOpen: true);

        writer.Write("%PDF-1.4\n");

        var offsets = new long[objects.Count];
        for (var i = 0; i < objects.Count; i++)
        {
            offsets[i] = writer.BaseStream.Position;
            writer.Write($"{i + 1} 0 obj\n");
            writer.Write(objects[i]);
            writer.Write("\nendobj\n");
        }

        var xrefOffset = writer.BaseStream.Position;
        writer.Write($"xref\n0 {objects.Count + 1}\n");
        writer.Write("0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            writer.Write($"{offset:D10} 00000 n \n");
        }

        writer.Write($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>Builds a single-page PDF with one text line per given string.</summary>
    public static byte[] BuildLines(
        IReadOnlyList<string> lines,
        double topY = 700,
        double lineGap = 14,
        int fontSize = 10,
        int width = 612,
        int height = 792)
    {
        var content = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            var y = topY - i * lineGap;
            content.Append($"BT /F1 {fontSize} Tf 72 {y} Td ({Escape(lines[i])}) Tj ET\n");
        }

        return BuildWithContent(content.ToString(), width, height, fontSize);
    }

    /// <summary>
    /// Builds a single-page PDF with a two-column body: each row places one line
    /// in the left column and one in the right column on the same baseline.
    /// </summary>
    public static byte[] BuildTwoColumn(
        IReadOnlyList<string> leftLines,
        IReadOnlyList<string> rightLines,
        double leftX = 72,
        double rightX = 330,
        double topY = 700,
        double lineGap = 14,
        int fontSize = 10,
        int width = 612,
        int height = 792)
    {
        var content = new StringBuilder();
        var rowCount = Math.Max(leftLines.Count, rightLines.Count);
        for (var i = 0; i < rowCount; i++)
        {
            var y = topY - i * lineGap;
            if (i < leftLines.Count)
            {
                content.Append($"BT /F1 {fontSize} Tf {leftX} {y} Td ({Escape(leftLines[i])}) Tj ET\n");
            }

            if (i < rightLines.Count)
            {
                content.Append($"BT /F1 {fontSize} Tf {rightX} {y} Td ({Escape(rightLines[i])}) Tj ET\n");
            }
        }

        return BuildWithContent(content.ToString(), width, height, fontSize);
    }

    /// <summary>
    /// Builds a single-page PDF with a simple table: a header row followed by data rows.
    /// Columns are placed at fixed x positions so the table detector can find them.
    /// </summary>
    public static byte[] BuildTable(
        IReadOnlyList<IReadOnlyList<string>> rows,
        double leftX = 72,
        double columnGap = 150,
        double topY = 700,
        double lineGap = 14,
        int fontSize = 10,
        int width = 612,
        int height = 792)
    {
        var content = new StringBuilder();
        for (var row = 0; row < rows.Count; row++)
        {
            var y = topY - row * lineGap;
            for (var column = 0; column < rows[row].Count; column++)
            {
                var x = leftX + column * columnGap;
                content.Append($"BT /F1 {fontSize} Tf {x} {y} Td ({Escape(rows[row][column])}) Tj ET\n");
            }
        }

        return BuildWithContent(content.ToString(), width, height, fontSize);
    }

    /// <summary>
    /// Builds a single-page PDF from explicit text runs (text, x, baseline y, font size).
    /// Useful for fixtures with page furniture (headers, footers) at arbitrary positions.
    /// </summary>
    public static byte[] BuildRuns(
        IReadOnlyList<(string Text, double X, double Y, int FontSize)> runs,
        int width = 612,
        int height = 792)
    {
        var content = new StringBuilder();
        foreach (var (text, x, y, fontSize) in runs)
        {
            content.Append($"BT /F1 {fontSize} Tf {x} {y} Td ({Escape(text)}) Tj ET\n");
        }

        return BuildWithContent(content.ToString(), width, height, fontSize: 10);
    }

    public static string WriteToTempFile(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pdfinsight-test-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, Build(text));
        return path;
    }

    public static string WriteBytesToTempFile(byte[] bytes)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pdfinsight-test-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>Builds a multi-page PDF with the specified number of pages, each containing the given text.</summary>
    public static byte[] BuildMultiPage(string text, int pageCount, int width = 612, int height = 792)
    {
        var escaped = Escape(text);
        var content = $"BT /F1 18 Tf 72 700 Td ({escaped}) Tj ET";
        var contentLength = Encoding.ASCII.GetByteCount(content);

        var objects = new List<string>();

        // Catalog
        objects.Add("<< /Type /Catalog /Pages 2 0 R >>");

        // Object numbering: 1 catalog, 2 pages tree, 3..2+pageCount page objects,
        // then pageCount content streams, then the font.
        var firstContentObject = 3 + pageCount;
        var fontObject = firstContentObject + pageCount;

        // Pages object with kids array
        var kidsRefs = string.Join(" ", Enumerable.Range(3, pageCount).Select(i => $"{i} 0 R"));
        objects.Add($"<< /Type /Pages /Kids [{kidsRefs}] /Count {pageCount} >>");

        // Page objects
        for (var i = 0; i < pageCount; i++)
        {
            objects.Add(
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] " +
                $"/Resources << /Font << /F1 {fontObject} 0 R >> >> /Contents {firstContentObject + i} 0 R >>");
        }

        // Content streams
        for (var i = 0; i < pageCount; i++)
        {
            objects.Add($"<< /Length {contentLength} >>\nstream\n{content}\nendstream");
        }

        // Font
        objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        using var stream = new MemoryStream();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, leaveOpen: true);

        writer.Write("%PDF-1.4\n");

        var offsets = new long[objects.Count];
        for (var i = 0; i < objects.Count; i++)
        {
            offsets[i] = writer.BaseStream.Position;
            writer.Write($"{i + 1} 0 obj\n");
            writer.Write(objects[i]);
            writer.Write("\nendobj\n");
        }

        var xrefOffset = writer.BaseStream.Position;
        writer.Write($"xref\n0 {objects.Count + 1}\n");
        writer.Write("0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            writer.Write($"{offset:D10} 00000 n \n");
        }

        writer.Write($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        writer.Flush();
        return stream.ToArray();
    }

    public static string WriteMultiPageToTempFile(string text, int pageCount)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pdfinsight-test-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, BuildMultiPage(text, pageCount));
        return path;
    }

    /// <summary>
    /// Builds a two-page PDF with a structural layer: a nested outline (bookmarks),
    /// a hyperlink annotation, a text (note) annotation and an image XObject on page 1.
    /// Used by the document-structure tests.
    /// </summary>
    public static byte[] BuildWithStructure()
    {
        var page1Content =
            "BT /F1 18 Tf 72 700 Td (Chapter one introduction) Tj ET\n" +
            "q 72 0 0 72 72 560 cm /Im1 Do Q\n";
        var page2Content = "BT /F1 18 Tf 72 700 Td (Chapter two details) Tj ET\n";

        var objects = new List<string>
        {
            // 1: catalog with an outline tree
            "<< /Type /Catalog /Pages 2 0 R /Outlines 6 0 R >>",

            // 2: page tree
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",

            // 3: page 1 (text + image + link and note annotations)
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] " +
            "/Resources << /Font << /F1 8 0 R >> /XObject << /Im1 9 0 R >> >> " +
            "/Contents 5 0 R /Annots [10 0 R 11 0 R] >>",

            // 4: page 2
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] " +
            "/Resources << /Font << /F1 8 0 R >> >> /Contents 7 0 R >>",

            // 5: page 1 content stream
            $"<< /Length {Encoding.ASCII.GetByteCount(page1Content)} >>\nstream\n{page1Content}\nendstream",

            // 6: outline root (two top-level items, the first has one child)
            "<< /Type /Outlines /First 12 0 R /Last 13 0 R /Count 3 >>",

            // 7: page 2 content stream
            $"<< /Length {Encoding.ASCII.GetByteCount(page2Content)} >>\nstream\n{page2Content}\nendstream",

            // 8: font
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",

            // 9: 1x1 grayscale image XObject
            "<< /Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray " +
            "/BitsPerComponent 8 /Length 1 >>\nstream\n\0\nendstream",

            // 10: link annotation covering the heading on page 1
            "<< /Type /Annot /Subtype /Link /Rect [72 690 290 720] /Border [0 0 0] " +
            "/A << /S /URI /URI (https://example.com/docs) >> >>",

            // 11: sticky-note annotation on page 1
            "<< /Type /Annot /Subtype /Text /Rect [300 690 320 710] " +
            "/Contents (Reviewer note) /T (Reviewer) >>",

            // 12: top-level bookmark 1 -> page 1, with a child bookmark
            "<< /Title (Chapter 1) /Parent 6 0 R /Next 13 0 R /First 14 0 R /Last 14 0 R " +
            "/Count 1 /Dest [3 0 R /Fit] >>",

            // 13: top-level bookmark 2 -> page 2
            "<< /Title (Chapter 2) /Parent 6 0 R /Prev 12 0 R /Dest [4 0 R /Fit] >>",

            // 14: child bookmark of Chapter 1 -> page 1
            "<< /Title (Section 1.1) /Parent 12 0 R /Dest [3 0 R /Fit] >>",
        };

        using var stream = new MemoryStream();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, leaveOpen: true);

        writer.Write("%PDF-1.4\n");

        var offsets = new long[objects.Count];
        for (var i = 0; i < objects.Count; i++)
        {
            offsets[i] = writer.BaseStream.Position;
            writer.Write($"{i + 1} 0 obj\n");
            writer.Write(objects[i]);
            writer.Write("\nendobj\n");
        }

        var xrefOffset = writer.BaseStream.Position;
        writer.Write($"xref\n0 {objects.Count + 1}\n");
        writer.Write("0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            writer.Write($"{offset:D10} 00000 n \n");
        }

        writer.Write($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        writer.Flush();
        return stream.ToArray();
    }

    private static byte[] BuildWithContent(string content, int width, int height, int fontSize)
    {
        var contentLength = Encoding.ASCII.GetByteCount(content);

        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {width} {height}] " +
            "/Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {contentLength} >>\nstream\n{content}\nendstream",
            $"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        };

        using var stream = new MemoryStream();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, leaveOpen: true);

        writer.Write("%PDF-1.4\n");

        var offsets = new long[objects.Count];
        for (var i = 0; i < objects.Count; i++)
        {
            offsets[i] = writer.BaseStream.Position;
            writer.Write($"{i + 1} 0 obj\n");
            writer.Write(objects[i]);
            writer.Write("\nendobj\n");
        }

        var xrefOffset = writer.BaseStream.Position;
        writer.Write($"xref\n0 {objects.Count + 1}\n");
        writer.Write("0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            writer.Write($"{offset:D10} 00000 n \n");
        }

        writer.Write($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");
        writer.Flush();
        return stream.ToArray();
    }

    private static string Escape(string text) =>
        text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
}
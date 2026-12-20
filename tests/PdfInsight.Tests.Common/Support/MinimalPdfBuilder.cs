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

    public static string WriteToTempFile(string text)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pdfinsight-test-{Guid.NewGuid():N}.pdf");
        File.WriteAllBytes(path, Build(text));
        return path;
    }

    private static string Escape(string text) =>
        text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
}
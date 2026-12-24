using System.Text;

namespace PdfInsight.Extract;

/// <summary>Builds the output Markdown document and flushes it incrementally to disk.</summary>
public sealed class BookWriter(string outputPath, string sourcePdf, string mode)
{
    private readonly StringBuilder _builder = new();

    public string Content => _builder.ToString();

    /// <summary>
    /// Loads the output of a previous interrupted run so a resumed extraction appends
    /// to it instead of overwriting the pages that were already written (CLI-4).
    /// </summary>
    public void LoadExisting()
    {
        if (File.Exists(outputPath))
        {
            _builder.Append(File.ReadAllText(outputPath));
        }
    }

    public void WriteHeader()
    {
        // A resumed run already has a header from the previous attempt.
        if (_builder.Length > 0)
        {
            return;
        }

        _builder.AppendLine(mode switch
        {
            "vlm" => "# Extracted via PdfInsight (mode=vlm, Qwen3-VL)",
            "hybrid" => "# Extracted via PdfInsight (mode=hybrid)",
            _ => "# Extracted via PdfInsight (mode=fast)",
        });
        _builder.AppendLine();
        _builder.AppendLine($"> Source: `{sourcePdf}`");
        _builder.AppendLine();
    }

    public void AppendPage(int number, string markdown)
    {
        _builder.AppendLine($"<!-- page {number} -->");
        _builder.AppendLine();
        _builder.AppendLine(markdown);
        _builder.AppendLine();
    }

    public Task FlushAsync(CancellationToken cancellationToken = default) =>
        File.WriteAllTextAsync(outputPath, _builder.ToString(), new UTF8Encoding(false), cancellationToken);
}
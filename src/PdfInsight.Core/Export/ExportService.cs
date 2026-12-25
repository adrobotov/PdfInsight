using System.Text;

namespace PdfInsight.Core.Export;

/// <summary>
/// Supported export formats.
/// </summary>
public enum ExportFormat
{
    /// <summary>Plain text.</summary>
    Text,
    /// <summary>Markdown.</summary>
    Markdown,
    /// <summary>LaTeX.</summary>
    LaTeX,
    /// <summary>HTML.</summary>
    HTML
}

/// <summary>
/// Service for exporting parsed PDF content to various formats.
/// </summary>
public sealed class ExportService
{
    /// <summary>
    /// Exports text content to the specified format.
    /// </summary>
    public string Export(string content, ExportFormat format)
    {
        return format switch
        {
            ExportFormat.Text => content,
            ExportFormat.Markdown => ExportToMarkdown(content),
            ExportFormat.LaTeX => ExportToLaTeX(content),
            ExportFormat.HTML => ExportToHTML(content),
            _ => content
        };
    }

    /// <summary>
    /// Exports multiple pages to a single document.
    /// </summary>
    public string ExportPages(IReadOnlyDictionary<int, string> pages, ExportFormat format)
    {
        var sb = new StringBuilder();

        foreach (var page in pages.OrderBy(p => p.Key))
        {
            if (sb.Length > 0)
            {
                sb.AppendLine();
                sb.AppendLine(format switch
                {
                    ExportFormat.Markdown => "---",
                    ExportFormat.LaTeX => "\\newpage",
                    ExportFormat.HTML => "<hr>",
                    _ => "----"
                });
                sb.AppendLine();
            }

            sb.Append(Export(page.Value, format));
        }

        return sb.ToString();
    }

    private static string ExportToMarkdown(string content)
    {
        // Simple markdown conversion: paragraphs become paragraphs,
        // lines starting with common markers become lists
        var sb = new StringBuilder();
        var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var inParagraph = false;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                if (inParagraph)
                {
                    sb.AppendLine();
                    inParagraph = false;
                }
                continue;
            }

            // Detect list items
            if (trimmed.StartsWith("- ") || trimmed.StartsWith("* ") || trimmed.StartsWith("• "))
            {
                if (!inParagraph)
                {
                    sb.AppendLine();
                    inParagraph = false;
                }
                sb.AppendLine(trimmed);
            }
            // Detect headers (ALL CAPS lines)
            else if (trimmed.Length > 0 && trimmed == trimmed.ToUpperInvariant() && trimmed.Length < 100)
            {
                if (inParagraph)
                {
                    sb.AppendLine();
                    inParagraph = false;
                }
                sb.AppendLine($"## {trimmed}");
            }
            else
            {
                if (!inParagraph)
                {
                    sb.AppendLine();
                    inParagraph = true;
                }
                sb.Append(trimmed);
                sb.Append(' ');
            }
        }

        if (inParagraph)
        {
            sb.AppendLine();
        }

        return sb.ToString().Trim();
    }

    private static string ExportToLaTeX(string content)
    {
        var sb = new StringBuilder();
        sb.AppendLine("\\documentclass{article}");
        sb.AppendLine("\\begin{document}");
        sb.AppendLine();

        var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                continue;
            }

            // Escape LaTeX special characters
            var escaped = EscapeLaTeX(trimmed);
            sb.AppendLine(escaped);
            sb.AppendLine();
        }

        sb.AppendLine("\\end{document}");
        return sb.ToString();
    }

    private static string ExportToHTML(string content)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html>");
        sb.AppendLine("<head><meta charset=\"utf-8\"><title>Exported Document</title></head>");
        sb.AppendLine("<body>");

        var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                sb.AppendLine("<p></p>");
                continue;
            }

            // Escape HTML special characters
            var escaped = EscapeHTML(trimmed);
            sb.AppendLine($"<p>{escaped}</p>");
        }

        sb.AppendLine("</body>");
        sb.AppendLine("</html>");
        return sb.ToString();
    }

    private static string EscapeLaTeX(string text)
    {
        return text
            .Replace("\\", "\\textbackslash{}")
            .Replace("{", "\\{")
            .Replace("}", "\\}")
            .Replace("$", "\\$")
            .Replace("&", "\\&")
            .Replace("%", "\\%")
            .Replace("#", "\\#")
            .Replace("_", "\\_")
            .Replace("^", "\\textasciicircum{}")
            .Replace("~", "\\textasciitilde{}");
    }

    private static string EscapeHTML(string text)
    {
        return text
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&#39;");
    }
}
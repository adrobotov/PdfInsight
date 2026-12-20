using System.Text;
using PdfInsight.Core.Models;

namespace PdfInsight.Core.Parsing;

/// <summary>Renders scored blocks to Markdown for the MCP response.</summary>
public static class MarkdownRenderer
{
    public static string Render(IReadOnlyList<PdfBlock> blocks)
    {
        var builder = new StringBuilder();
        foreach (var block in blocks)
        {
            var text = Normalise(block.Text);
            if (text.Length == 0)
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.AppendLine();
                builder.AppendLine();
            }

            if (block.Type == BlockType.Heading)
            {
                builder.Append("## ").Append(text);
            }
            else if (block.Type == BlockType.TableGuess)
            {
                // Render table blocks as-is; they may contain structured data.
                builder.Append(text);
            }
            else
            {
                builder.Append(text);
            }
        }

        return builder.ToString();
    }

    /// <summary>Collapses runs of whitespace that PdfPig emits around line breaks.</summary>
    private static string Normalise(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
using System.Text.Json;

namespace PdfInsight.Extract;

/// <summary>
/// Orchestrates extraction of a whole PDF through the MCP tools: page-count probe,
/// then either VLM page-by-page reading or batched fast text-layer parsing.
/// </summary>
public sealed class BookExtractor(McpHttpClient client)
{
    public async Task RunAsync(
        CliOptions options,
        BookWriter writer,
        Action<string> log,
        CancellationToken cancellationToken = default)
    {
        // The path forwarded to the MCP server. In containers the host path differs;
        // --server-path lets the caller supply the server-side path.
        var pdfArg = options.ServerPath ?? options.InputPdf.Replace('\\', '/');
        var progressPath = options.OutputMd + ".progress";

        await client.InitializeAsync(cancellationToken);

        // CLI-4: automatic resume. An interrupted run leaves <out.md>.progress with the
        // last fully written page; the next invocation skips everything up to it and
        // appends to the existing markdown instead of overwriting it.
        var resumeAfter = 0;
        if (File.Exists(progressPath) &&
            int.TryParse((await File.ReadAllTextAsync(progressPath, cancellationToken)).Trim(), out var done) &&
            done > 0)
        {
            resumeAfter = done;
            writer.LoadExisting();
        }

        writer.WriteHeader();

        // 1. Detect page count via a cheap single-page parse.
        var first = await client.CallToolAsync("parse_pdf", new
        {
            path = pdfArg,
            mode = "fast",
            pages = "1",
        }, cancellationToken);
        var total = JsonDocument.Parse(first).RootElement.GetProperty("pages_total").GetInt32();

        var from = Math.Max(options.StartPage, resumeAfter + 1);
        var to = Math.Min(total, options.EndPage ?? total);
        if (from > to)
        {
            log($"Nothing to extract: pages {from}..{to} are already done (total={total}).");
            TryDelete(progressPath);
            await writer.FlushAsync(cancellationToken);
            return;
        }

        log($"Total pages: {total}; extracting {from}..{to} (mode={options.Mode})" +
            (resumeAfter > 0 ? $", resuming after page {resumeAfter}" : string.Empty));

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        if (options.Mode == "vlm")
        {
            for (var page = from; page <= to; page++)
            {
                var toolArgs = new Dictionary<string, object>
                {
                    ["path"] = pdfArg,
                    ["page"] = page,
                };
                if (options.Dpi is int dpi) toolArgs["dpi"] = dpi;
                if (options.Instruction is string instruction) toolArgs["instruction"] = instruction;

                var json = await client.CallToolAsync("inspect_region", toolArgs, cancellationToken);
                var markdown = JsonDocument.Parse(json).RootElement
                    .GetProperty("markdown").GetString() ?? string.Empty;

                writer.AppendPage(page, markdown);
                ReportProgress(log, stopwatch, page, from, to);

                // Incremental flush so a long run leaves a usable partial file and the
                // progress marker matches what is actually on disk.
                await writer.FlushAsync(cancellationToken);
                await File.WriteAllTextAsync(progressPath, page.ToString(), cancellationToken);
            }
        }
        else
        {
            // hybrid goes through parse_pdf in hybrid mode (text layer + VLM repair);
            // fast is the text-layer-only parse.
            var parseMode = options.Mode == "hybrid" ? "hybrid" : "fast";
            for (var start = from; start <= to; start += options.BatchSize)
            {
                var end = Math.Min(start + options.BatchSize - 1, to);
                var range = start == end ? $"{start}" : $"{start}-{end}";

                var json = await client.CallToolAsync("parse_pdf", new
                {
                    path = pdfArg,
                    mode = parseMode,
                    pages = range,
                }, cancellationToken);

                using var pageDoc = JsonDocument.Parse(json);
                foreach (var page in pageDoc.RootElement.GetProperty("pages").EnumerateArray())
                {
                    var number = page.GetProperty("page").GetInt32();
                    var markdown = page.GetProperty("markdown").GetString() ?? string.Empty;
                    writer.AppendPage(number, markdown);
                }

                ReportProgress(log, stopwatch, end, from, to);
                await writer.FlushAsync(cancellationToken);
                await File.WriteAllTextAsync(progressPath, end.ToString(), cancellationToken);
            }
        }

        await writer.FlushAsync(cancellationToken);
        TryDelete(progressPath);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
        }
    }

    private static void ReportProgress(Action<string> log, System.Diagnostics.Stopwatch sw, int done, int from, int to)
    {
        var span = Math.Max(1, to - from + 1);
        var pct = (int)Math.Round((done - from + 1) * 100.0 / span);
        log($"  page {done}/{to}  ({pct}%, {sw.Elapsed.TotalSeconds:N0}s)");
    }
}
using System.Net.Http;
using System.Text;
using System.Text.Json;

// Extracts a PDF to a single Markdown file through PdfInsight.McpWeb.
//
// Two modes:
//   --mode fast   text layer only (parse_pdf). Fast, no VLM. Math formulas lose
//                  their structure because the PDF text layer flattens them.
//   --mode vlm    every page is rasterised and read by the vision model
//                  (inspect_region, whole page). Slow, but restores formulas.
//
// Usage:
//   dotnet run -c Release -- "D:\path\book.pdf" "out.md"
//        [--endpoint URL] [--mode fast|vlm] [--dpi N] [--instruction TEXT]
//        [--start N] [--end N] [--server-path PATH]

if (args.Length < 2)
{
    Console.Error.WriteLine(
        "usage: extract-book <in.pdf> <out.md> [--mode fast|vlm] [--endpoint URL] " +
        "[--dpi N] [--start N] [--end N] [--instruction TEXT] [--server-path PATH]");
    return 1;
}

var inPdf = args[0];
var outMd = args[1];
var endpoint = "http://localhost:5198/mcp";
var mode = "fast";
int? dpi = null;
int startPage = 1;
int endPage = int.MaxValue;
string? instruction = null;
// Path as seen by the MCP server (may differ from the host path when the server
// runs in a container with a mounted volume). Defaults to inPdf.
string? serverPath = null;

for (var i = 2; i < args.Length; i++)
{
    if (args[i] == "--endpoint" && i + 1 < args.Length) endpoint = args[++i];
    else if (args[i] == "--mode" && i + 1 < args.Length) mode = args[++i];
    else if (args[i] == "--dpi" && i + 1 < args.Length) dpi = int.Parse(args[++i]);
    else if (args[i] == "--start" && i + 1 < args.Length) startPage = int.Parse(args[++i]);
    else if (args[i] == "--end" && i + 1 < args.Length) endPage = int.Parse(args[++i]);
    else if (args[i] == "--instruction" && i + 1 < args.Length) instruction = args[++i];
    else if (args[i] == "--server-path" && i + 1 < args.Length) serverPath = args[++i];
}

if (mode is not ("fast" or "vlm"))
{
    Console.Error.WriteLine($"Unknown mode '{mode}'. Use 'fast' or 'vlm'.");
    return 1;
}

if (!File.Exists(inPdf))
{
    Console.Error.WriteLine($"PDF not found: {inPdf}");
    return 1;
}

// The path forwarded to the MCP server. If the server runs in a container with a
// mounted volume, the host path and the container path differ; --server-path lets
// the caller supply the container-side path. Otherwise we forward inPdf as-is
// (backslashes converted to forward slashes for JSON/POSIX friendliness).
var pdfArg = serverPath ?? inPdf.Replace('\\', '/');

using var http = new HttpClient
{
    Timeout = TimeSpan.FromHours(6),
};

var sw = System.Diagnostics.Stopwatch.StartNew();
var sb = new StringBuilder();
sb.AppendLine(mode == "vlm"
    ? "# Extracted via PdfInsight (mode=vlm, Qwen3-VL)"
    : "# Extracted via PdfInsight (mode=fast)");
sb.AppendLine();
sb.AppendLine($"> Source: `{inPdf}`");
sb.AppendLine();

// 1. Detect page count via a cheap single-page parse.
var first = await CallToolAsync(http, endpoint, "parse_pdf", new
{
    path = pdfArg,
    mode = "fast",
    pages = "1",
});
int total = JsonDocument.Parse(first).RootElement.GetProperty("pages_total").GetInt32();
var from = Math.Max(1, startPage);
var to = Math.Min(total, endPage);
Console.WriteLine($"Total pages: {total}; extracting {from}..{to} (mode={mode})");

if (mode == "vlm")
{
    // 2a. VLM mode: read every page through the vision model. inspect_region with
    //     no bbox rasterises the whole page and returns the model's markdown.
    //     This is slow (~100s/page), so we flush to disk after every page: the
    //     partial file is usable and a restart can skip already-done pages.
    for (var page = from; page <= to; page++)
    {
        var toolArgs = new Dictionary<string, object>
        {
            ["path"] = pdfArg,
            ["page"] = page,
        };
        if (dpi is int d) toolArgs["dpi"] = d;
        if (instruction is string ins) toolArgs["instruction"] = ins;

        var json = await CallToolAsync(http, endpoint, "inspect_region", toolArgs);
        var markdown = JsonDocument.Parse(json).RootElement
            .GetProperty("markdown").GetString() ?? string.Empty;

        AppendPage(sb, page, markdown);
        ReportProgress(sw, page, from, to);

        // Incremental flush so a long run leaves a usable partial file.
        await File.WriteAllTextAsync(outMd, sb.ToString(), new UTF8Encoding(false));
    }
}
else
{
    // 2b. Fast mode: text-layer batch parse. Batches `--batch` pages per request
    //     (default 50) to keep each response a sane size.
    var batchSize = 50;
    for (var i = 2; i < args.Length; i++)
    {
        if (args[i] == "--batch" && i + 1 < args.Length) { batchSize = int.Parse(args[++i]); break; }
    }

    for (var start = from; start <= to; start += batchSize)
    {
        var end = Math.Min(start + batchSize - 1, to);
        var range = start == end ? $"{start}" : $"{start}-{end}";

        var json = await CallToolAsync(http, endpoint, "parse_pdf", new
        {
            path = pdfArg,
            mode = "fast",
            pages = range,
        });

        using var pageDoc = JsonDocument.Parse(json);
        foreach (var page in pageDoc.RootElement.GetProperty("pages").EnumerateArray())
        {
            var number = page.GetProperty("page").GetInt32();
            var markdown = page.GetProperty("markdown").GetString() ?? string.Empty;
            AppendPage(sb, number, markdown);
        }

        ReportProgress(sw, end, from, to);
    }
}

// 3. Write UTF-8 without BOM.
await File.WriteAllTextAsync(outMd, sb.ToString(), new UTF8Encoding(false));
sw.Stop();
var sizeKb = Math.Round(new FileInfo(outMd).Length / 1024.0, 1);
Console.WriteLine($"Done: {outMd} ({sizeKb} KB, {sw.Elapsed.TotalSeconds:N0}s)");
return 0;

static void AppendPage(StringBuilder sb, int number, string markdown)
{
    sb.AppendLine($"<!-- page {number} -->");
    sb.AppendLine();
    sb.AppendLine(markdown);
    sb.AppendLine();
}

static void ReportProgress(System.Diagnostics.Stopwatch sw, int done, int from, int to)
{
    var span = Math.Max(1, to - from + 1);
    var pct = Math.Round(100.0 * (done - from + 1) / span);
    Console.WriteLine($"  page {done}/{to}  ({pct}%, {sw.Elapsed.TotalSeconds:N0}s)");
}

static async Task<string> CallToolAsync(HttpClient http, string endpoint, string tool, object arguments)
{
    var payload = new
    {
        jsonrpc = "2.0",
        id = 1,
        method = "tools/call",
        @params = new { name = tool, arguments },
    };

    using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
    {
        Content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json"),
    };
    request.Headers.Accept.ParseAdd("application/json");
    request.Headers.Accept.ParseAdd("text/event-stream");

    using var response = await http.SendAsync(request);
    var body = await response.Content.ReadAsStringAsync();

    // The stateless MCP handler answers as an SSE stream: lines look like
    // "event: message" / "data: {json}". Pull the first data: payload.
    var line = body.Split('\n').FirstOrDefault(l => l.StartsWith("data:", StringComparison.Ordinal));
    var data = line is null ? body : line["data:".Length..].Trim();

    using var envelope = JsonDocument.Parse(data);
    var result = envelope.RootElement.GetProperty("result");
    if (result.TryGetProperty("isError", out var isError) && isError.GetBoolean())
    {
        var msg = result.GetProperty("content")[0].GetProperty("text").GetString();
        throw new InvalidOperationException($"tool '{tool}' errored: {msg}");
    }

    return result.GetProperty("content")[0].GetProperty("text").GetString() ?? string.Empty;
}

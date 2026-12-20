using System.Net.Http;
using System.Text;
using System.Text.Json;

// Extracts a PDF to a single Markdown file through PdfInsight.McpWeb.
// Usage:
//   dotnet run -c Release -- "D:\path\book.pdf" "out.md" [--endpoint URL] [--batch N]

if (args.Length < 2)
{
    Console.Error.WriteLine("usage: extract-book <in.pdf> <out.md> [--endpoint URL] [--batch N]");
    return 1;
}

var inPdf = args[0];
var outMd = args[1];
var endpoint = "http://localhost:5198/mcp";
var batch = 50;
// Path as seen by the MCP server (may differ from the host path when the server
// runs in a container with a mounted volume). Defaults to inPdf.
var serverPath = (string?)null;

for (var i = 2; i < args.Length; i++)
{
    if (args[i] == "--endpoint" && i + 1 < args.Length) endpoint = args[++i];
    else if (args[i] == "--batch" && i + 1 < args.Length) batch = int.Parse(args[++i]);
    else if (args[i] == "--server-path" && i + 1 < args.Length) serverPath = args[++i];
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
    Timeout = TimeSpan.FromMinutes(20),
};

var sw = System.Diagnostics.Stopwatch.StartNew();
var sb = new StringBuilder();
sb.AppendLine("# Extracted via PdfInsight (mode=fast)");
sb.AppendLine();
sb.AppendLine($"> Source: `{inPdf}`");
sb.AppendLine();

// 1. Detect page count.
var first = await CallToolAsync(http, endpoint, "parse_pdf", new
{
    path = pdfArg,
    mode = "fast",
    pages = "1",
});
var doc = JsonDocument.Parse(first);
var root = doc.RootElement;
int total = root.GetProperty("pages_total").GetInt32();
Console.WriteLine($"Total pages: {total}");

// 2. Batch through the document.
for (var start = 1; start <= total; start += batch)
{
    var end = Math.Min(start + batch - 1, total);
    var range = $"{start}-{end}";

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
        sb.AppendLine($"<!-- page {number} -->");
        sb.AppendLine();
        sb.AppendLine(markdown);
        sb.AppendLine();
    }

    Console.WriteLine($"  pages {range}  ({sw.Elapsed.TotalSeconds:N0}s)");
}

// 3. Write UTF-8 without BOM.
await File.WriteAllTextAsync(outMd, sb.ToString(), new UTF8Encoding(false));
sw.Stop();
var sizeKb = Math.Round(new FileInfo(outMd).Length / 1024.0, 1);
Console.WriteLine($"Done: {outMd} ({sizeKb} KB, {sw.Elapsed.TotalSeconds:N0}s)");
return 0;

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

using PdfInsight.Extract;

// Extracts a PDF to a single Markdown file through PdfInsight.McpWeb.
//
// Two modes:
//   --mode fast   text layer only (parse_pdf). Fast, no VLM.
//   --mode vlm    every page is rasterised and read by the vision model
//                 (inspect_region, whole page). Slow, but restores formulas.
//
// Run with: dotnet run --project tools/extract-book -- "book.pdf" "out.md" [options]

var parsed = CliParser.Parse(args);
if (parsed.ShowHelp)
{
    Console.WriteLine(CliParser.Usage);
    return 0;
}

if (parsed.Error is not null || parsed.Options is null)
{
    Console.Error.WriteLine(parsed.Error);
    Console.Error.WriteLine(CliParser.Usage);
    return 1;
}

var options = parsed.Options;
if (!File.Exists(options.InputPdf))
{
    Console.Error.WriteLine($"PDF not found: {options.InputPdf}");
    return 1;
}

using var http = new HttpClient
{
    Timeout = TimeSpan.FromHours(6),
};

var client = new McpHttpClient(http, options.Endpoint, options.ApiKey);
var writer = new BookWriter(options.OutputMd, options.InputPdf, options.Mode);
var extractor = new BookExtractor(client);

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    // CLI-4: Ctrl+C cancels the current request; progress stays on disk and the
    // next run resumes from the last fully extracted page.
    eventArgs.Cancel = true;
    cts.Cancel();
};

try
{
    await extractor.RunAsync(options, writer, Console.WriteLine, cts.Token);
    var sizeKb = Math.Round(new FileInfo(options.OutputMd).Length / 1024.0, 1);
    Console.WriteLine($"Done: {options.OutputMd} ({sizeKb} KB)");
    return 0;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Cancelled. Run the same command again to resume.");
    return 130;
}
catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or IOException)
{
    Console.Error.WriteLine($"Extraction failed: {ex.Message}");
    return 1;
}
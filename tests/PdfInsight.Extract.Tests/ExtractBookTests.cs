using System.Net;
using System.Text;
using PdfInsight.Extract;

namespace PdfInsight.Extract.Tests;

public class CliParserTests
{
    [Fact]
    public void Help_flag_requests_help()
    {
        var result = CliParser.Parse(["--help"]);

        Assert.True(result.ShowHelp);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Missing_positional_arguments_is_an_error()
    {
        var result = CliParser.Parse([]);

        Assert.False(result.ShowHelp);
        Assert.Contains("two positional arguments", result.Error);
    }

    [Fact]
    public void Unknown_mode_is_an_error()
    {
        var result = CliParser.Parse(["in.pdf", "out.md", "--mode", "turbo"]);

        Assert.Contains("Unknown mode 'turbo'", result.Error);
    }

    [Fact]
    public void Batch_option_is_parsed_in_the_common_parser()
    {
        var result = CliParser.Parse(["in.pdf", "out.md", "--batch", "10", "--mode", "fast"]);

        Assert.Null(result.Error);
        Assert.Equal(10, result.Options!.BatchSize);
        Assert.Equal("fast", result.Options.Mode);
    }

    [Fact]
    public void End_before_start_is_an_error()
    {
        var result = CliParser.Parse(["in.pdf", "out.md", "--start", "5", "--end", "3"]);

        Assert.Contains("--end must be greater than or equal to --start", result.Error);
    }

    [Fact]
    public void Non_numeric_dpi_is_an_error()
    {
        var result = CliParser.Parse(["in.pdf", "out.md", "--dpi", "abc"]);

        Assert.Contains("--dpi must be a positive integer", result.Error);
    }

    [Fact]
    public void Equals_syntax_is_supported()
    {
        var result = CliParser.Parse(["in.pdf", "out.md", "--dpi=200", "--endpoint=http://example/mcp"]);

        Assert.Null(result.Error);
        Assert.Equal(200, result.Options!.Dpi);
        Assert.Equal("http://example/mcp", result.Options.Endpoint);
    }

    [Fact]
    public void Hybrid_mode_is_accepted()
    {
        var result = CliParser.Parse(["in.pdf", "out.md", "--mode", "hybrid"]);

        Assert.Null(result.Error);
        Assert.Equal("hybrid", result.Options!.Mode);
    }
}

public class BookExtractorTests : IDisposable
{
    private readonly string _tempDir =
        Path.Combine(Path.GetTempPath(), $"pdfinsight-extract-{Guid.NewGuid():N}");

    public BookExtractorTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
            // Best-effort cleanup.
        }
    }

    private static HttpResponseMessage Json(int status, string body, string? sessionId = null)
    {
        var response = new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (sessionId is not null)
        {
            response.Headers.TryAddWithoutValidation("Mcp-Session-Id", sessionId);
        }

        return response;
    }

    private static string ToolOk(string text) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 1,
            result = new { content = new[] { new { type = "text", text } } },
        });

    [Fact]
    public async Task Resume_skips_already_done_pages_and_appends()
    {
        var output = Path.Combine(_tempDir, "book.md");
        var progress = output + ".progress";
        File.WriteAllText(output, "# Extracted via PdfInsight (mode=fast)\n\n<!-- page 1 -->\n\nPage one text\n");
        File.WriteAllText(progress, "1");

        var requestedPages = new List<string>();
        var handler = new HttpMessageHandlerStub(request =>
        {
            var body = request.Content!.ReadAsStringAsync().Result;
            if (body.Contains("initialize") && !body.Contains("notifications"))
            {
                return Json(200, """{"jsonrpc":"2.0","id":0,"result":{}}""", "session-1");
            }

            if (body.Contains("notifications/initialized"))
            {
                return Json(202, "");
            }

            // Probe request (mode=fast, pages=1) returns the page count; the extraction
            // request must skip page 1 and ask only for the remaining range.
            if (body.Contains("\"pages\":\"1\"") && body.Contains("\"mode\":\"fast\""))
            {
                return Json(200, ToolOk("""{"pages_total":2}"""));
            }

            requestedPages.Add(body);
            return Json(200, ToolOk("""{"pages":[{"page":2,"markdown":"Page two text"}]}"""));
        });

        using var http = new HttpClient(handler);
        var client = new McpHttpClient(http, "http://test/mcp", null, maxAttempts: 1, baseDelay: TimeSpan.Zero);
        var options = new CliOptions(
            InputPdf: "in.pdf",
            OutputMd: output,
            Mode: "fast",
            StartPage: 1);
        var writer = new BookWriter(output, "in.pdf", "fast");

        await new BookExtractor(client).RunAsync(options, writer, _ => { });

        var request = Assert.Single(requestedPages);
        Assert.Contains("\"pages\":\"2\"", request);
        Assert.DoesNotContain("\"pages\":\"1\"", request);

        var content = await File.ReadAllTextAsync(output);
        Assert.Contains("Page one text", content);
        Assert.Contains("Page two text", content);
        Assert.False(File.Exists(progress), "progress marker must be removed after a completed run");
    }

    [Fact]
    public async Task Hybrid_mode_calls_parse_pdf_with_hybrid_mode()
    {
        var output = Path.Combine(_tempDir, "book-hybrid.md");
        string? extractionBody = null;
        var handler = new HttpMessageHandlerStub(request =>
        {
            var body = request.Content!.ReadAsStringAsync().Result;
            if (body.Contains("initialize") && !body.Contains("notifications"))
            {
                return Json(200, """{"jsonrpc":"2.0","id":0,"result":{}}""", "session-1");
            }

            if (body.Contains("notifications/initialized"))
            {
                return Json(202, "");
            }

            if (body.Contains("\"pages\":\"1\"") && body.Contains("\"mode\":\"fast\""))
            {
                return Json(200, ToolOk("""{"pages_total":1}"""));
            }

            extractionBody = body;
            return Json(200, ToolOk("""{"pages":[{"page":1,"markdown":"Hybrid page"}]}"""));
        });

        using var http = new HttpClient(handler);
        var client = new McpHttpClient(http, "http://test/mcp", null, maxAttempts: 1, baseDelay: TimeSpan.Zero);
        var options = new CliOptions(InputPdf: "in.pdf", OutputMd: output, Mode: "hybrid");
        var writer = new BookWriter(output, "in.pdf", "hybrid");

        await new BookExtractor(client).RunAsync(options, writer, _ => { });

        Assert.NotNull(extractionBody);
        Assert.Contains("\"mode\":\"hybrid\"", extractionBody);
        Assert.Contains("Hybrid page", await File.ReadAllTextAsync(output));
    }

    private sealed class HttpMessageHandlerStub(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}

public class SseParserTests
{
    [Fact]
    public void Multi_line_data_is_joined_into_one_event()
    {
        var body = "event: message\ndata: {\"jsonrpc\":\"2.0\",\ndata: \"result\":{}}\n\n";

        var events = SseParser.ParseEvents(body);

        Assert.Single(events);
        Assert.Equal("{\"jsonrpc\":\"2.0\",\n\"result\":{}}", events[0]);
    }

    [Fact]
    public void Multiple_events_are_split_by_blank_lines()
    {
        var body = "data: one\n\ndata: two\n\n";

        var events = SseParser.ParseEvents(body);

        Assert.Equal(["one", "two"], events);
    }

    [Fact]
    public void Crlf_line_endings_are_handled()
    {
        var body = "data: first\r\ndata: second\r\n\r\n";

        var events = SseParser.ParseEvents(body);

        Assert.Single(events);
        Assert.Equal("first\nsecond", events[0]);
    }
}

public class McpHttpClientTests
{
    private static HttpResponseMessage Json(int status, string body, string? sessionId = null)
    {
        var response = new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        if (sessionId is not null)
        {
            response.Headers.TryAddWithoutValidation("Mcp-Session-Id", sessionId);
        }

        return response;
    }

    private static HttpResponseMessage ToolOk(string text) =>
        Json(200, System.Text.Json.JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 1,
            result = new { content = new[] { new { type = "text", text } } },
        }));

    private static string InitializeOk => """{"jsonrpc":"2.0","id":0,"result":{}}""";

    [Fact]
    public async Task Retries_transient_503_then_succeeds()
    {
        var calls = 0;
        var handler = new ScriptedHandler(request =>
        {
            calls++;
            var body = request.Content!.ReadAsStringAsync().Result;
            if (body.Contains("notifications/initialized"))
            {
                return Json(202, "");
            }

            if (body.Contains("initialize"))
            {
                return calls switch
                {
                    1 => Json(503, "busy"),
                    2 => Json(200, InitializeOk, "session-1"),
                    _ => Json(200, InitializeOk, "session-1"),
                };
            }

            return ToolOk("payload");
        });
        using var http = new HttpClient(handler);
        var client = new McpHttpClient(http, "http://test/mcp", null, maxAttempts: 3, baseDelay: TimeSpan.Zero);

        await client.InitializeAsync();
        var result = await client.CallToolAsync("parse_pdf", new { });

        Assert.Equal("payload", result);
        Assert.Equal("session-1", client.SessionId);
    }

    [Fact]
    public async Task Recreates_session_on_404_and_repeats_the_call()
    {
        var toolCalls = 0;
        var initializeCalls = 0;
        var handler = new ScriptedHandler(request =>
        {
            var body = request.Content!.ReadAsStringAsync().Result;
            if (body.Contains("notifications/initialized"))
            {
                return Json(202, "");
            }

            if (body.Contains("initialize"))
            {
                initializeCalls++;
                return Json(200, InitializeOk, initializeCalls == 1 ? "session-1" : "session-2");
            }

            toolCalls++;
            return toolCalls == 1 ? Json(404, "unknown session") : ToolOk("recovered");
        });
        using var http = new HttpClient(handler);
        var client = new McpHttpClient(http, "http://test/mcp", null, maxAttempts: 1, baseDelay: TimeSpan.Zero);

        await client.InitializeAsync();
        var result = await client.CallToolAsync("parse_pdf", new { });

        Assert.Equal("recovered", result);
        Assert.Equal(2, toolCalls);
        Assert.Equal("session-2", client.SessionId);
    }

    [Fact]
    public async Task Parses_multiline_sse_response()
    {
        const string sse =
            "event: message\ndata: {\"jsonrpc\":\"2.0\",\"id\":1,\ndata: \"result\":{\"content\":[{\"type\":\"text\",\"text\":\"hello\"}]}}\n\n";
        var handler = new ScriptedHandler(request =>
        {
            var body = request.Content!.ReadAsStringAsync().Result;
            if (body.Contains("initialize")) return Json(200, InitializeOk, "s1");
            if (body.Contains("notifications/initialized")) return Json(202, "");
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(sse, Encoding.UTF8, "text/event-stream"),
            };
        });
        using var http = new HttpClient(handler);
        var client = new McpHttpClient(http, "http://test/mcp", null);

        await client.InitializeAsync();
        var result = await client.CallToolAsync("parse_pdf", new { });

        Assert.Equal("hello", result);
    }

    [Fact]
    public async Task Tool_isError_payload_becomes_exception()
    {
        var handler = new ScriptedHandler(request =>
        {
            var body = request.Content!.ReadAsStringAsync().Result;
            if (body.Contains("initialize")) return Json(200, InitializeOk, "s1");
            if (body.Contains("notifications/initialized")) return Json(202, "");
            return Json(200, """{"jsonrpc":"2.0","id":1,"result":{"isError":true,"content":[{"type":"text","text":"File not found"}]}}""");
        });
        using var http = new HttpClient(handler);
        var client = new McpHttpClient(http, "http://test/mcp", null);

        await client.InitializeAsync();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.CallToolAsync("parse_pdf", new { }));

        Assert.Contains("File not found", ex.Message);
    }

    private sealed class ScriptedHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(responder(request));
        }
    }
}
using System.Diagnostics;
using System.Text.Json;
using PdfInsight.Tests.Support;

namespace PdfInsight.McpServer.Tests;

/// <summary>
/// TEST-2: real end-to-end check of the stdio transport. Starts the compiled
/// <c>PdfInsight.McpServer</c> process, drives the JSON-RPC protocol over stdin/stdout
/// and asserts the handshake, the tool list and a parse_pdf call.
/// </summary>
public class StdioEndToEndTests
{
    private static string FindServerDll()
    {
        var configuration =
#if DEBUG
            "Debug";
#else
            "Release";
#endif
        var path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory,
            "..", "..", "..", "..", "..",
            "src", "PdfInsight.McpServer", "bin", configuration, "net10.0", "PdfInsight.McpServer.dll"));
        Assert.True(File.Exists(path), $"Server assembly not found at {path}");
        return path;
    }

    private static async Task SendAsync(StreamWriter writer, object payload)
    {
        await writer.WriteLineAsync(JsonSerializer.Serialize(payload));
        await writer.FlushAsync();
    }

    private static async Task<JsonElement> ReadMessageAsync(
        StreamReader reader,
        int expectedId,
        List<string> stdoutLines)
    {
        // The server may emit logging notifications (no id) before the response;
        // skip them until the JSON-RPC response with the expected id arrives.
        // Every line is collected so the test can assert stdout carries protocol
        // traffic only — plain-text logs must never reach it.
        while (true)
        {
            var line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));
            Assert.False(string.IsNullOrWhiteSpace(line), "Server closed stdout before answering.");
            stdoutLines.Add(line!);
            using var document = JsonDocument.Parse(line!);
            var root = document.RootElement;
            if (root.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number && id.GetInt32() == expectedId)
            {
                return root.Clone();
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stdio_server_completes_handshake_lists_tools_and_parses_a_pdf(bool explicitFileAccess)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"pdfinsight-stdio-{Guid.NewGuid():N}");
        var cacheDir = Path.Combine(tempDir, "cache");
        Directory.CreateDirectory(tempDir);
        try
        {
            var pdfPath = Path.Combine(tempDir, "sample.pdf");
            File.WriteAllBytes(pdfPath, MinimalPdfBuilder.Build("Stdio end to end report text"));

            var startInfo = new ProcessStartInfo("dotnet", $"\"{FindServerDll()}\"")
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(FindServerDll())!,
            };
            if (explicitFileAccess)
            {
                startInfo.Environment["PDFINSIGHT_FileAccess__Enabled"] = "true";
                startInfo.Environment["PDFINSIGHT_FileAccess__AllowedDirectories__0"] = tempDir;
            }

            startInfo.Environment["PDFINSIGHT_Vlm__Enabled"] = "false";
            startInfo.Environment["PDFINSIGHT_Cache__Directory"] = cacheDir;

            using var process = Process.Start(startInfo);
            Assert.NotNull(process);

            var stderrTask = process!.StandardError.ReadToEndAsync();
            var stdoutLines = new List<string>();

            try
            {
                await SendAsync(process.StandardInput, new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    method = "initialize",
                    @params = new
                    {
                        protocolVersion = "2025-06-18",
                        capabilities = new { },
                        clientInfo = new { name = "stdio-e2e", version = "1.0" },
                    },
                });

                var init = await ReadMessageAsync(process.StandardOutput, 1, stdoutLines);
                Assert.True(init.TryGetProperty("result", out var initResult), $"initialize failed: {init}");
                Assert.True(initResult.TryGetProperty("protocolVersion", out _), "missing protocolVersion in initialize result");

                await SendAsync(process.StandardInput, new
                {
                    jsonrpc = "2.0",
                    method = "notifications/initialized",
                });

                await SendAsync(process.StandardInput, new
                {
                    jsonrpc = "2.0",
                    id = 2,
                    method = "tools/list",
                });
                var list = await ReadMessageAsync(process.StandardOutput, 2, stdoutLines);
                Assert.True(list.TryGetProperty("result", out var listResult), $"tools/list response: {list}");
                Assert.True(listResult.TryGetProperty("tools", out var tools), $"tools/list result: {listResult}");
                var listText = tools.ToString();
                Assert.Contains("parse_pdf", listText);
                Assert.Contains("inspect_region", listText);
                Assert.Contains("diff_engines", listText);
                Assert.Contains("get_document_structure", listText);

                await SendAsync(process.StandardInput, new
                {
                    jsonrpc = "2.0",
                    id = 3,
                    method = "tools/call",
                    @params = new
                    {
                        name = "parse_pdf",
                        arguments = new { path = pdfPath, mode = "fast" },
                    },
                });
                var call = await ReadMessageAsync(process.StandardOutput, 3, stdoutLines);
                Assert.True(call.TryGetProperty("result", out var callResult), $"tools/call response: {call}");
                Assert.False(
                    callResult.TryGetProperty("isError", out var isError) && isError.GetBoolean(),
                    $"parse_pdf returned an error: {callResult}");
                var text = callResult.GetProperty("content")[0].GetProperty("text").GetString();
                Assert.Contains("Stdio end to end report text", text);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
            }

            var stderr = await stderrTask;
            Assert.DoesNotContain("Unhandled exception", stderr);

            // SRV-5: stdout is reserved for JSON-RPC; plain-text logs must never
            // appear there (they are routed to stderr by AddStdioLogging).
            Assert.NotEmpty(stdoutLines);
            foreach (var line in stdoutLines)
            {
                using var document = JsonDocument.Parse(line);
                Assert.Equal("2.0", document.RootElement.GetProperty("jsonrpc").GetString());
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* best effort */ }
        }
    }
}
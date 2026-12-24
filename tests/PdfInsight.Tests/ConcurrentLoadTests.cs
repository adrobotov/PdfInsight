using PdfInsight.Core.Models;
using PdfInsight.Core.Pipeline;
using PdfInsight.Tests.Support;

namespace PdfInsight.Tests;

/// <summary>
/// TEST-5: load test for concurrent pipeline calls. Several parses of distinct
/// documents run in parallel against the same pipeline instance; results must not
/// leak between calls and the shared limiters must not deadlock.
/// </summary>
public class ConcurrentLoadTests : IDisposable
{
    private readonly string _cacheDirectory =
        Path.Combine(Path.GetTempPath(), $"pdfinsight-load-{Guid.NewGuid():N}");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_cacheDirectory))
            {
                Directory.Delete(_cacheDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Best-effort cleanup.
        }
    }

    [Fact]
    public async Task Concurrent_parses_of_distinct_documents_do_not_interfere()
    {
        var pipeline = TestPipeline.Create(
            "http://127.0.0.1:1",
            cacheDirectory: _cacheDirectory,
            vlmEnabled: false);
        const int documents = 8;

        var files = Enumerable.Range(0, documents)
            .Select(i =>
            {
                var text = $"Concurrent document number {i} with unique payload token{i}";
                return (Index: i, Path: MinimalPdfBuilder.WriteToTempFile(text), Text: text);
            })
            .ToList();

        try
        {
            var results = await Task.WhenAll(files.Select(file =>
                Task.Run(() => pipeline.ParseAsync(file.Path, "fast"))));

            Assert.Equal(documents, results.Length);
            for (var i = 0; i < documents; i++)
            {
                var page = Assert.Single(results[i].Pages);
                Assert.Contains($"token{i}", page.Markdown);
                Assert.DoesNotContain("token" + ((i + 1) % documents), page.Markdown);
                Assert.Equal(PageKind.Text, page.Kind);
            }
        }
        finally
        {
            foreach (var file in files)
            {
                try
                {
                    File.Delete(file.Path);
                }
                catch (IOException)
                {
                }
            }
        }
    }
}
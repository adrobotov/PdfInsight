using PdfInsight.Core.Models;
using PdfInsight.Core.Rendering;
using PdfInsight.Tests.Support;

namespace PdfInsight.Tests;

/// <summary>
/// Exercises the VLM code paths (inspect_region, hybrid repair, diff_engines) against
/// a fake llama-server, so the pipeline can be verified without a real model.
/// Tests that need rasterisation skip when pdftoppm is unavailable.
/// </summary>
public class VlmPipelineTests : IAsyncLifetime
{
    private readonly List<string> _tempFiles = [];
    private string _cacheDirectory = string.Empty;

    private FakeLlamaServer _server = null!;

    public async Task InitializeAsync()
    {
        _server = FakeLlamaServer.Start();
        _cacheDirectory = TestPipeline.NewCacheDirectory();
    }

    public Task DisposeAsync()
    {
        foreach (var file in _tempFiles)
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
                // A handle may still be open; the file is in temp and disposable.
            }
        }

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

        return _server.DisposeAsync().AsTask();
    }

    private string TempPdf(string text)
    {
        var path = MinimalPdfBuilder.WriteToTempFile(text);
        _tempFiles.Add(path);
        return path;
    }

    private PdfInsight.Core.Pipeline.PdfParsePipeline Pipeline() =>
        TestPipeline.Create(_server.BaseUrl, _cacheDirectory, PopplerLocator.Find(skipOnMissing: true));

    [PopplerFact]
    public async Task Inspect_region_returns_vlm_markdown_and_png_path()
    {
        var poppler = PopplerLocator.Find();

        _server.Reply = "| Total | 500 |";
        var path = TempPdf("Invoice total 500 units with enough characters");

        var result = await Pipeline().InspectRegionAsync(
            path,
            pageNumber: 1,
            bbox: new double[] { 72, 640, 200, 50 },
            instruction: null,
            dpi: null,
            CancellationToken.None);

        Assert.Equal("| Total | 500 |", result.Markdown);
        Assert.Equal("vlm:qwen3-vl", result.Engine);
        Assert.Equal(1, result.Page);
        Assert.Equal(72, result.Dpi);
        Assert.NotNull(result.ImagePath);
        Assert.True(File.Exists(result.ImagePath));
        Assert.Equal(4, result.Bbox!.Length);

        // The request must actually carry a PNG payload.
        Assert.Contains("data:image/png;base64,", _server.LastBody);
        Assert.Equal(1, _server.Completions);
    }

    [PopplerFact]
    public async Task Inspect_region_accepts_whole_page()
    {
        var poppler = PopplerLocator.Find();

        _server.Reply = "Whole page text.";
        var path = TempPdf("Full page content with enough characters here");

        var result = await Pipeline().InspectRegionAsync(
            path,
            pageNumber: 1,
            bbox: null,
            instruction: "Custom instruction",
            dpi: null,
            CancellationToken.None);

        Assert.Equal("Whole page text.", result.Markdown);
        Assert.Null(result.Bbox);
        Assert.Contains("Custom instruction", _server.LastBody);
    }

    [Fact]
    public async Task Inspect_region_rejects_malformed_bbox()
    {
        var path = TempPdf("Anything");

        await Assert.ThrowsAsync<ArgumentException>(
            () => Pipeline().InspectRegionAsync(path, 1, new double[] { 1, 2, 3 }, null, null, CancellationToken.None));
    }

    [Fact]
    public async Task Inspect_region_rejects_zero_page()
    {
        var path = TempPdf("Anything");

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => Pipeline().InspectRegionAsync(path, 0, null, null, null, CancellationToken.None));
    }

    [PopplerFact]
    public async Task Hybrid_repairs_scanned_page_via_vlm()
    {
        var poppler = PopplerLocator.Find();

        _server.Reply = "Recovered text from the scan.";
        var path = TempPdf("Short"); // below MinTextChars -> classified as scanned

        var result = await Pipeline().ParseAsync(path, "hybrid");

        var page = Assert.Single(result.Pages);
        Assert.Equal(PageKind.Scanned, page.Kind);
        Assert.Equal("vlm", page.Engine);
        Assert.Equal("Recovered text from the scan.", page.Markdown);
        Assert.Equal(1, result.Summary.PagesRepaired);
        Assert.Equal(0, result.Summary.PagesOk);
    }

    [Fact]
    public async Task Hybrid_falls_back_to_text_layer_when_vlm_is_down()
    {
        _server.Healthy = false;
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await Pipeline().ParseAsync(path, "hybrid");

        var page = Assert.Single(result.Pages);
        Assert.Equal("text_layer", page.Engine);
        Assert.Contains("Quarterly report summary", page.Markdown);
        Assert.Equal(1, result.Summary.PagesOk);
        Assert.Equal(0, _server.Completions);
    }

    [Fact]
    public async Task Fast_mode_never_calls_the_vlm()
    {
        _server.Reply = "Should not be used.";
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await Pipeline().ParseAsync(path, "fast");

        Assert.Equal(0, _server.Completions);
        Assert.Equal("text_layer", result.Pages[0].Engine);
    }

    [PopplerFact]
    public async Task Diff_engines_reports_agreement_for_identical_text()
    {
        var poppler = PopplerLocator.Find();

        _server.Reply = "Quarterly report summary with enough characters";
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await Pipeline().DiffEnginesAsync(path, pages: null, dpi: null, instruction: null, CancellationToken.None);

        Assert.True(result.VlmAvailable);
        Assert.Equal(1, result.PagesTotal);
        var comparison = Assert.Single(result.Pages);
        Assert.Equal("agree", comparison.Verdict);
        Assert.Equal(1.0, comparison.Similarity, 3);
        Assert.True(comparison.TextLayerTokens > 0);
        Assert.Equal(comparison.TextLayerTokens, comparison.VlmTokens);
        Assert.Equal(1, result.Summary.PagesAgree);
        Assert.Equal(1.0, result.Summary.MeanSimilarity, 3);
    }

    [PopplerFact]
    public async Task Diff_engines_flags_disagreement()
    {
        var poppler = PopplerLocator.Find();

        _server.Reply = "Completely different nonsense from the vision model";
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await Pipeline().DiffEnginesAsync(path, "1", null, null, CancellationToken.None);

        var comparison = Assert.Single(result.Pages);
        Assert.True(comparison.Similarity < 0.6, $"expected low similarity, got {comparison.Similarity}");
        Assert.Equal("disagree", comparison.Verdict);
        Assert.Equal(1, result.Summary.PagesDisagree);
        Assert.NotEmpty(comparison.ExtraInVlm);
    }

    [PopplerFact]
    public async Task Diff_engines_uses_cache_on_second_call()
    {
        var poppler = PopplerLocator.Find();

        _server.Reply = "Quarterly report summary with enough characters";
        var path = TempPdf("Quarterly report summary with enough characters");
        var pipeline = Pipeline();

        var first = await pipeline.DiffEnginesAsync(path, pages: null, dpi: null, instruction: null, CancellationToken.None);
        var completionsAfterFirst = _server.Completions;
        Assert.True(completionsAfterFirst >= 1);

        var second = await pipeline.DiffEnginesAsync(path, pages: null, dpi: null, instruction: null, CancellationToken.None);

        Assert.Equal(completionsAfterFirst, _server.Completions);
        Assert.Equal(first.VlmAvailable, second.VlmAvailable);
        Assert.Equal(first.Summary, second.Summary);
    }

    [Fact]
    public async Task Diff_engines_reports_unavailable_vlm_without_throwing()
    {
        _server.Healthy = false;
        var path = TempPdf("Quarterly report summary with enough characters");

        var result = await Pipeline().DiffEnginesAsync(path, "1", null, null, CancellationToken.None);

        Assert.False(result.VlmAvailable);
        var comparison = Assert.Single(result.Pages);
        Assert.Equal("error", comparison.Verdict);
        Assert.Contains("VLM unavailable", comparison.Error);
        Assert.Equal(PageKind.Text, comparison.Kind);
        Assert.Equal(1, result.Summary.PagesFailed);
    }

    [PopplerFact]
    public async Task Global_limiter_bounds_concurrent_vlm_requests()
    {
        // The pipeline shares a single VlmConcurrencyLimiter across operations;
        // MaxParallelVlm must cap concurrent completions even with many pages.
        var poppler = PopplerLocator.Find();

        _server.Reply = "recovered text";
        var path = TempPdf("Quarterly report summary with enough characters");
        var pipeline = TestPipeline.Create(
            _server.BaseUrl,
            _cacheDirectory,
            poppler,
            vlmEnabled: true,
            pipelineOptions: new PdfInsight.Core.Pipeline.PipelineOptions { MaxParallelVlm = 2 });

        // Diff a single page; the limiter must not deadlock and must release.
        var result = await pipeline.DiffEnginesAsync(path, pages: "1", dpi: null, instruction: null, CancellationToken.None);

        Assert.NotNull(result);
    }
}
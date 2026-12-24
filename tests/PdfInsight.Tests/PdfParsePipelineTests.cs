using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Cache;
using PdfInsight.Core.Models;
using PdfInsight.Core.Parsing;
using PdfInsight.Core.Pipeline;
using PdfInsight.Core.Rendering;
using PdfInsight.Core.Routing;
using PdfInsight.Core.Scoring;
using PdfInsight.Core.Security;
using PdfInsight.Core.Vlm;
using PdfInsight.Tests.Support;

namespace PdfInsight.Tests;

public class PdfParsePipelineTests : IDisposable
{
    private readonly string _cacheDirectory = Path.Combine(Path.GetTempPath(), $"pdfinsight-cache-{Guid.NewGuid():N}");
    private readonly List<string> _tempFiles = [];

    private PdfParsePipeline CreatePipeline(bool vlmEnabled = false)
    {
        var vlmOptions = new VlmOptions { Enabled = vlmEnabled };
        var pipelineOptions = new PipelineOptions();
        return new PdfParsePipeline(
            new PdfTextExtractor(),
            new PageRouter(new RouterOptions()),
            new ConfidenceScorer(new ScoringOptions()),
            new PdfRenderer(new RenderingOptions()),
            new VlmClient(new HttpClient(), vlmOptions),
            new FileParseCache(_cacheDirectory),
            new PngCache(_cacheDirectory),
            new AllowAllFileAccessPolicy(),
            new VlmConcurrencyLimiter(pipelineOptions.MaxParallelVlm),
            Options.Create(new ScoringOptions()),
            Options.Create(vlmOptions),
            Options.Create(pipelineOptions),
            NullLogger<PdfParsePipeline>.Instance);
    }

    [Fact]
    public async Task Fast_mode_parses_generated_pdf()
    {
        var path = MinimalPdfBuilder.WriteToTempFile("Quarterly report summary with enough characters");
        _tempFiles.Add(path);

        var result = await CreatePipeline().ParseAsync(path, "fast");

        Assert.Equal(1, result.PagesTotal);
        var page = Assert.Single(result.Pages);
        Assert.Equal(PageKind.Text, page.Kind);
        Assert.Equal("text_layer", page.Engine);
        Assert.Contains("Quarterly report summary", page.Markdown);
        Assert.Equal(1, result.Summary.PagesOk);
    }

    [Fact]
    public async Task Short_text_page_is_classified_as_scanned()
    {
        var path = MinimalPdfBuilder.WriteToTempFile("Short");
        _tempFiles.Add(path);

        var result = await CreatePipeline().ParseAsync(path, "fast");

        Assert.Equal(PageKind.Scanned, result.Pages[0].Kind);
        Assert.Equal(string.Empty, result.Pages[0].Markdown);
    }

    [Fact]
    public async Task Fast_mode_uses_cache_on_second_call()
    {
        var path = MinimalPdfBuilder.WriteToTempFile("Cached content");
        _tempFiles.Add(path);

        var pipeline = CreatePipeline();
        var first = await pipeline.ParseAsync(path, "fast");
        var second = await pipeline.ParseAsync(path, "fast");

        Assert.Equal(first.PagesTotal, second.PagesTotal);
        Assert.Equal(first.Pages[0].Markdown, second.Pages[0].Markdown);
    }

    [Fact]
    public async Task Corrupted_cache_entry_is_replaced_by_fresh_parse()
    {
        var path = MinimalPdfBuilder.WriteToTempFile("Corrupted cache handling test text");
        _tempFiles.Add(path);

        var pipeline = CreatePipeline();
        var first = await pipeline.ParseAsync(path, "fast");

        var cacheFile = Assert.Single(Directory.GetFiles(_cacheDirectory, "v2-*.json"));
        await File.WriteAllTextAsync(cacheFile, "{ this is not valid json");

        var second = await pipeline.ParseAsync(path, "fast");

        Assert.Equal(first.Pages[0].Markdown, second.Pages[0].Markdown);
        Assert.Equal(first.PagesTotal, second.PagesTotal);
    }

    [Fact]
    public async Task Unknown_mode_throws()
    {
        var path = MinimalPdfBuilder.WriteToTempFile("Mode check");
        _tempFiles.Add(path);

        await Assert.ThrowsAsync<ArgumentException>(() => CreatePipeline().ParseAsync(path, "turbo"));
    }

    [Fact]
    public async Task Missing_file_throws()
    {
        await Assert.ThrowsAsync<FileNotFoundException>(
            () => CreatePipeline().ParseAsync(Path.Combine(Path.GetTempPath(), "no-such-file.pdf"), "fast"));
    }

    [Fact]
    public async Task Inspect_region_checks_vlm_enabled_before_rendering()
    {
        var path = MinimalPdfBuilder.WriteToTempFile("Anything");
        _tempFiles.Add(path);
        var pipeline = TestPipeline.Create(
            "http://127.0.0.1:1",
            _cacheDirectory,
            popplerPath: "definitely-not-pdftoppm",
            vlmEnabled: false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => pipeline.InspectRegionAsync(path, 1, null, null, null));

        Assert.Contains("VLM is disabled", ex.Message);
    }

    [Theory]
    [InlineData("model")]
    [InlineData("temperature")]
    [InlineData("maxTokens")]
    [InlineData("sendScanned")]
    [InlineData("minTextChars")]
    public async Task Changing_significant_setting_invalidates_cache(string setting)
    {
        var path = MinimalPdfBuilder.WriteToTempFile("Quarterly report summary with enough characters");
        _tempFiles.Add(path);

        await TestPipeline.Create("http://127.0.0.1:1", _cacheDirectory, vlmEnabled: false)
            .ParseAsync(path, "fast");
        Assert.Single(Directory.GetFiles(_cacheDirectory, "v2-*.json"));

        var pipeline = setting switch
        {
            "model" => TestPipeline.Create(
                "http://127.0.0.1:1", _cacheDirectory,
                vlmOptions: new VlmOptions { Enabled = false, Model = "other-model" }),
            "temperature" => TestPipeline.Create(
                "http://127.0.0.1:1", _cacheDirectory,
                vlmOptions: new VlmOptions { Enabled = false, Temperature = 0.5 }),
            "maxTokens" => TestPipeline.Create(
                "http://127.0.0.1:1", _cacheDirectory,
                vlmOptions: new VlmOptions { Enabled = false, MaxTokens = 1024 }),
            "sendScanned" => TestPipeline.Create(
                "http://127.0.0.1:1", _cacheDirectory, vlmEnabled: false,
                pipelineOptions: new PipelineOptions { SendScannedPagesToVlm = false }),
            "minTextChars" => TestPipeline.Create(
                "http://127.0.0.1:1", _cacheDirectory, vlmEnabled: false,
                routerOptions: new RouterOptions { MinTextChars = 10 }),
            _ => throw new ArgumentOutOfRangeException(nameof(setting)),
        };

        await pipeline.ParseAsync(path, "fast");

        Assert.Equal(2, Directory.GetFiles(_cacheDirectory, "v2-*.json").Length);
    }

    [Fact]
    public async Task Same_settings_reuse_cache_across_pipeline_instances()
    {
        var path = MinimalPdfBuilder.WriteToTempFile("Quarterly report summary with enough characters");
        _tempFiles.Add(path);

        await TestPipeline.Create("http://127.0.0.1:1", _cacheDirectory, vlmEnabled: false)
            .ParseAsync(path, "fast");
        await TestPipeline.Create("http://127.0.0.1:1", _cacheDirectory, vlmEnabled: false)
            .ParseAsync(path, "fast");

        Assert.Single(Directory.GetFiles(_cacheDirectory, "v2-*.json"));
    }

    [Fact]
    public async Task Document_info_separates_language_from_script()
    {
        var path = MinimalPdfBuilder.WriteToTempFile(
            "The annual report shows that the revenue grew and the costs stayed flat across all regions");
        _tempFiles.Add(path);

        var result = await CreatePipeline().ParseAsync(path, "fast");

        Assert.NotNull(result.DocumentInfo);
        Assert.Equal("en", result.DocumentInfo!.Language);
        Assert.Equal("latin", result.DocumentInfo.Script);
    }

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            File.Delete(file);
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
    }
}
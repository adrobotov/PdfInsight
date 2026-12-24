using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Vlm;
using PdfInsight.McpTools.Hosting;

namespace PdfInsight.McpServer.Tests;

/// <summary>
/// SRV-4: every options section is validated at host start, so a misconfiguration
/// fails fast with a readable message instead of at the first tool call.
/// </summary>
public class OptionsValidationTests
{
    [Theory]
    [InlineData("Scoring:LowConfidenceThreshold", "2")]
    [InlineData("Scoring:DigitRatioThreshold", "-1")]
    [InlineData("Scoring:FragmentedWordLength", "0")]
    [InlineData("Routing:MinTextChars", "-5")]
    [InlineData("Rendering:PopplerPath", "")]
    [InlineData("Rendering:Dpi", "10")]
    [InlineData("Rendering:Dpi", "700")]
    [InlineData("Rendering:TimeoutSeconds", "0")]
    [InlineData("Vlm:BaseUrl", "")]
    [InlineData("Vlm:BaseUrl", "not-a-url")]
    [InlineData("Vlm:Temperature", "-1")]
    [InlineData("Vlm:MaxTokens", "0")]
    [InlineData("Vlm:TimeoutSeconds", "0")]
    [InlineData("Vlm:HealthTimeoutSeconds", "0")]
    [InlineData("Vlm:MaxAttempts", "0")]
    [InlineData("Vlm:RetryDelayMs", "-1")]
    [InlineData("Vlm:RetryMaxDelayMs", "-1")]
    [InlineData("Vlm:MaxResponseBodyBytes", "0")]
    [InlineData("Pipeline:MaxParallelVlm", "0")]
    [InlineData("Cache:MaxSizeMb", "-1")]
    [InlineData("Cache:TtlHours", "-1")]
    [InlineData("FileAccess:AllowedDirectories:0", "")]
    public async Task Invalid_options_fail_at_startup(string key, string value)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { [key] = value });
        builder.Services.AddPdfInsightCore(builder.Configuration);
        using var host = builder.Build();

        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Valid_options_start_cleanly()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Vlm:BaseUrl"] = "http://127.0.0.1:1",
        });
        builder.Services.AddPdfInsightCore(builder.Configuration);
        using var host = builder.Build();

        await host.StartAsync(CancellationToken.None);
        await host.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Vlm_engine_resolves_from_the_container()
    {
        // SRV-7: the pipeline depends on IVlmEngine, so an alternative backend can
        // replace VlmClient without touching the services.
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Vlm:BaseUrl"] = "http://127.0.0.1:1",
        });
        builder.Services.AddPdfInsightCore(builder.Configuration);
        using var host = builder.Build();

        var engine = host.Services.GetRequiredService<IVlmEngine>();
        Assert.IsType<VlmClient>(engine);
    }
}
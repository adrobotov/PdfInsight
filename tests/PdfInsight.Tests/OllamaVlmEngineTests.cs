using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Vlm;
using Xunit;

namespace PdfInsight.Tests;

/// <summary>
/// Tests for Ollama VLM engine (stage 12.1).
/// </summary>
public class OllamaVlmEngineTests
{
    [Fact]
    public void Constructor_SetsTimeout()
    {
        var options = Options.Create(new VlmOptions
        {
            Provider = "ollama",
            TimeoutSeconds = 30,
        });

        using var http = new HttpClient { BaseAddress = new Uri("http://localhost:11434") };
        var logger = NullLogger<OllamaVlmEngine>.Instance;
        
        var engine = new OllamaVlmEngine(http, options.Value, logger);

        // Timeout should be set from options
        Assert.Equal(TimeSpan.FromSeconds(30), http.Timeout);
    }

    [Fact]
    public async Task IsAvailableAsync_ReturnsFalse_WhenServerUnavailable()
    {
        var options = Options.Create(new VlmOptions
        {
            Provider = "ollama",
            HealthTimeoutSeconds = 1,
        });

        // Use a non-existent host to ensure connection fails
        using var http = new HttpClient { BaseAddress = new Uri("http://192.0.2.1:11434") }; // TEST-NET-1, reserved for documentation
        var logger = NullLogger<OllamaVlmEngine>.Instance;
        
        var engine = new OllamaVlmEngine(http, options.Value, logger);

        var available = await engine.IsAvailableAsync();

        Assert.False(available);
    }

    [Fact]
    public void VlmOptions_ProviderDefault_IsLlamaServer()
    {
        var options = new VlmOptions();

        Assert.Equal("llama-server", options.Provider);
    }

    [Fact]
    public void VlmOptions_ProviderCanBeSet()
    {
        var options = new VlmOptions
        {
            Provider = "ollama",
        };

        Assert.Equal("ollama", options.Provider);
    }
}
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace PdfInsight.McpWeb.Tests;

/// <summary>
/// Liveness must depend only on the process being alive, while readiness reports
/// the real state of its dependencies (VLM and Poppler). This lets Docker restart
/// a dead process without marking a fast-only deployment unhealthy.
/// </summary>
public class HealthEndpointTests
{
    private static WebApplicationFactory<Program> Factory(Action<IWebHostBuilder> configure) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(configure);

    private static void Configure(IWebHostBuilder builder, params (string Key, string? Value)[] settings) =>
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => s.Value)));

    [Fact]
    public async Task Live_endpoint_is_ok_even_when_vlm_is_unreachable()
    {
        using var factory = Factory(b => Configure(b, ("Vlm:BaseUrl", "http://127.0.0.1:1")));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_endpoint_is_unavailable_when_vlm_is_unreachable()
    {
        using var factory = Factory(b => Configure(b, ("Vlm:BaseUrl", "http://127.0.0.1:1")));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [PopplerFact]
    public async Task Ready_endpoint_is_ok_when_vlm_is_disabled()
    {
        using var factory = Factory(b => Configure(b,
            ("Vlm:Enabled", "false"),
            ("Vlm:BaseUrl", "http://127.0.0.1:1")));
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

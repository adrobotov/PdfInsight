using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Rendering;
using PdfInsight.Core.Vlm;
using PdfInsight.McpTools.Health;

namespace PdfInsight.McpWeb.Tests;

/// <summary>
/// TEST-4: unit tests for the dependency health checks and the HTTPS-redirect guard.
/// </summary>
public class HealthChecksTests
{
    private static readonly HealthCheckContext Context = new()
    {
        Registration = new HealthCheckRegistration("test", _ => null!, HealthStatus.Unhealthy, null),
    };

    [Fact]
    public async Task Vlm_check_is_degraded_when_vlm_is_disabled()
    {
        var options = Options.Create(new VlmOptions { Enabled = false });
        var vlm = new VlmClient(new HttpClient(), options.Value);
        var check = new VlmHealthCheck(vlm, options);

        var result = await check.CheckHealthAsync(Context);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains("fast-only", result.Description);
    }

    [Fact]
    public async Task Vlm_check_is_unhealthy_when_the_server_is_unreachable()
    {
        var options = Options.Create(new VlmOptions
        {
            Enabled = true,
            BaseUrl = "http://127.0.0.1:1",
            HealthTimeoutSeconds = 1,
        });
        var http = new HttpClient { BaseAddress = new Uri(options.Value.BaseUrl) };
        var vlm = new VlmClient(http, options.Value);
        var check = new VlmHealthCheck(vlm, options);

        var result = await check.CheckHealthAsync(Context);

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
        Assert.Contains("not reachable", result.Description);
    }

    [PopplerFact]
    public async Task Poppler_check_is_healthy_when_pdftoppm_is_installed()
    {
        var check = new PopplerHealthCheck();

        var result = await check.CheckHealthAsync(Context);

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.NotNull(PopplerLocator.Find(skipOnMissing: true));
    }

    [Fact]
    public async Task RequireHttps_redirects_plain_http_requests()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Security:RequireHttps"] = "true",
                ["Security:HttpsPort"] = "7107",
                ["Vlm:BaseUrl"] = "http://127.0.0.1:1",
            })));

        var security = factory.Services.GetRequiredService<IOptions<PdfInsight.McpWeb.Security.WebSecurityOptions>>().Value;
        Assert.True(security.RequireHttps, "Security:RequireHttps override did not bind");

        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
        var location = response.Headers.Location?.ToString();
        Assert.NotNull(location);
        Assert.StartsWith("https://", location);
        Assert.Contains(":7107", location);
    }
}
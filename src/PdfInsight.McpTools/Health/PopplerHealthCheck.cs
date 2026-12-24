using Microsoft.Extensions.Diagnostics.HealthChecks;
using PdfInsight.Core.Rendering;

namespace PdfInsight.McpTools.Health;

/// <summary>
/// Health check that verifies pdftoppm (Poppler) is available. Reports
/// <see cref="HealthStatus.Unhealthy"/> when it is missing, because rasterisation
/// (inspect_region, hybrid repair, diff_engines) will fail without it.
/// </summary>
public sealed class PopplerHealthCheck : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var poppler = PopplerLocator.Find(skipOnMissing: true);
        return Task.FromResult(poppler is null
            ? HealthCheckResult.Unhealthy("pdftoppm (Poppler) is not installed or not on PATH.")
            : HealthCheckResult.Healthy($"pdftoppm found at {poppler}."));
    }
}

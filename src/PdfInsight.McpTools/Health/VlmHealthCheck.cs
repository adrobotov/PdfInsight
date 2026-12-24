using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Vlm;

namespace PdfInsight.McpTools.Health;

/// <summary>
/// Health check that probes the configured llama-server instance. Reports
/// <see cref="HealthStatus.Degraded"/> when VLM is disabled by configuration (a valid
/// state for fast-only deployments) and <see cref="HealthStatus.Unhealthy"/> when it is
/// enabled but unreachable, so load balancers can pull the node out of rotation.
/// </summary>
public sealed class VlmHealthCheck(VlmClient vlm, IOptions<VlmOptions> options) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var vlmOptions = options.Value;
        if (!vlmOptions.Enabled)
        {
            return HealthCheckResult.Degraded("VLM is disabled (Vlm:Enabled=false); running in fast-only mode.");
        }

        try
        {
            var available = await vlm.IsAvailableAsync(cancellationToken);
            return available
                ? HealthCheckResult.Healthy($"llama-server at {vlmOptions.BaseUrl} is reachable.")
                : HealthCheckResult.Unhealthy($"llama-server at {vlmOptions.BaseUrl} is not reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy($"llama-server probe failed: {ex.Message}", ex);
        }
    }
}

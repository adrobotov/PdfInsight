using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.DependencyInjection;

namespace PdfInsight.McpWeb.Observability;

/// <summary>
/// In-process counters backing the <c>/metrics</c> endpoint. Kept intentionally small
/// and allocation-free: enough to alert on error rate and latency without an external
/// metrics stack.
/// </summary>
public sealed class MetricsStore
{
    private long _requestsTotal;
    private long _requestsErrors;
    private long _durationTicks;
    private readonly ConcurrentDictionary<int, long> _byStatus = new();

    public void Record(int statusCode, long elapsedTicks)
    {
        Interlocked.Increment(ref _requestsTotal);
        Interlocked.Add(ref _durationTicks, elapsedTicks);
        if (statusCode >= 400)
        {
            Interlocked.Increment(ref _requestsErrors);
        }

        _byStatus.AddOrUpdate(statusCode, 1, (_, count) => count + 1);
    }

    public string RenderPrometheus()
    {
        var total = Interlocked.Read(ref _requestsTotal);
        var errors = Interlocked.Read(ref _requestsErrors);
        var ticks = Interlocked.Read(ref _durationTicks);
        var seconds = TimeSpan.FromTicks(ticks).TotalSeconds;

        var builder = new StringBuilder();
        builder.AppendLine("# TYPE pdfinsight_http_requests_total counter");
        builder.AppendLine($"pdfinsight_http_requests_total {total.ToString(CultureInfo.InvariantCulture)}");
        builder.AppendLine("# TYPE pdfinsight_http_errors_total counter");
        builder.AppendLine($"pdfinsight_http_errors_total {errors.ToString(CultureInfo.InvariantCulture)}");
        builder.AppendLine("# TYPE pdfinsight_http_request_duration_seconds_sum counter");
        builder.AppendLine($"pdfinsight_http_request_duration_seconds_sum {seconds.ToString("0.######", CultureInfo.InvariantCulture)}");
        builder.AppendLine("# TYPE pdfinsight_http_request_duration_seconds_count counter");
        builder.AppendLine($"pdfinsight_http_request_duration_seconds_count {total.ToString(CultureInfo.InvariantCulture)}");
        builder.AppendLine("# TYPE pdfinsight_http_responses_total counter");

        foreach (var (status, count) in _byStatus.OrderBy(pair => pair.Key))
        {
            builder.AppendLine($"pdfinsight_http_responses_total{{status=\"{status}\"}} {count.ToString(CultureInfo.InvariantCulture)}");
        }

        return builder.ToString();
    }
}

public static class ObservabilityExtensions
{
    public const string CorrelationIdHeader = "X-Correlation-Id";

    public static IServiceCollection AddPdfInsightObservability(this IServiceCollection services)
    {
        services.AddSingleton<MetricsStore>();
        return services;
    }

    /// <summary>
    /// Adds correlation-id propagation and an audit log line per HTTP request, then
    /// counts the request for <c>/metrics</c>. Health probes are excluded from the audit
    /// log to keep logs focused on tool traffic.
    /// </summary>
    public static IApplicationBuilder UsePdfInsightObservability(this IApplicationBuilder app)
    {
        var metrics = app.ApplicationServices.GetRequiredService<MetricsStore>();
        var logger = app.ApplicationServices.GetRequiredService<ILogger<MetricsStore>>();

        return app.Use(async (context, next) =>
        {
            var correlationId = context.Request.Headers[CorrelationIdHeader].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(correlationId))
            {
                correlationId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
            }

            context.Response.Headers[CorrelationIdHeader] = correlationId;
            context.TraceIdentifier = correlationId;

            var stopwatch = Stopwatch.StartNew();
            try
            {
                await next(context);
            }
            finally
            {
                stopwatch.Stop();
                metrics.Record(context.Response.StatusCode, stopwatch.Elapsed.Ticks);

                if (!context.Request.Path.StartsWithSegments("/health"))
                {
                    using (logger.BeginScope(new Dictionary<string, object>
                    {
                        ["CorrelationId"] = correlationId,
                    }))
                    {
                        logger.LogInformation(
                            "audit http {Method} {Path} -> {StatusCode} in {ElapsedMs} ms (correlation {CorrelationId})",
                            context.Request.Method,
                            context.Request.Path,
                            context.Response.StatusCode,
                            stopwatch.ElapsedMilliseconds,
                            correlationId);
                    }
                }
            }
        });
    }

    /// <summary>Exposes Prometheus text metrics at <c>/metrics</c>.</summary>
    public static IEndpointRouteBuilder MapPdfInsightMetrics(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/metrics", (MetricsStore metrics) =>
            Results.Text(metrics.RenderPrometheus(), "text/plain; version=0.0.4"));
        return endpoints;
    }
}
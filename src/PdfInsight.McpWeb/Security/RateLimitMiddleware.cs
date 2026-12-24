using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace PdfInsight.McpWeb.Security;

/// <summary>Configuration for the /mcp rate limiter (token bucket per client key).</summary>
public sealed class RateLimitOptions
{
    /// <summary>Master switch; when false the middleware is a pass-through.</summary>
    public bool Enabled { get; set; }

    /// <summary>Maximum number of requests in the bucket before it is exhausted.</summary>
    public int TokenLimit { get; set; } = 60;

    /// <summary>How many tokens are added back each period.</summary>
    public int TokensPerPeriod { get; set; } = 60;

    /// <summary>Replenishment period in seconds.</summary>
    public int ReplenishmentPeriodSeconds { get; set; } = 60;
}

/// <summary>
/// Token-bucket rate limiter for the <c>/mcp</c> endpoint. The bucket key is the bearer
/// token when present, otherwise the remote IP address. Exceeding the limit answers 429
/// with a <c>Retry-After</c> header. Other paths pass through untouched.
/// </summary>
public sealed class RateLimitMiddleware(RequestDelegate next)
{
    // One middleware instance per application pipeline, so buckets are isolated per host.
    private readonly ConcurrentDictionary<string, TokenBucket> _buckets = new();

    public async Task InvokeAsync(HttpContext context, IOptions<RateLimitOptions> options)
    {
        var config = options.Value;
        if (!config.Enabled || !context.Request.Path.StartsWithSegments("/mcp"))
        {
            await next(context);
            return;
        }

        var key = context.Request.Headers.Authorization.FirstOrDefault()
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";

        var bucket = _buckets.GetOrAdd(key, _ => new TokenBucket(
            config.TokenLimit,
            config.TokensPerPeriod,
            TimeSpan.FromSeconds(config.ReplenishmentPeriodSeconds)));

        if (!bucket.TryAcquire())
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.Response.Headers.RetryAfter = config.ReplenishmentPeriodSeconds.ToString();
            await context.Response.WriteAsync("Rate limit exceeded.");
            return;
        }

        await next(context);
    }

    /// <summary>Minimal token bucket with lazy replenishment on each acquire.</summary>
    private sealed class TokenBucket(int capacity, int tokensPerPeriod, TimeSpan period)
    {
        private readonly object _gate = new();
        private double _tokens = capacity;
        private DateTimeOffset _lastRefill = DateTimeOffset.UtcNow;

        public bool TryAcquire()
        {
            lock (_gate)
            {
                var now = DateTimeOffset.UtcNow;
                var periods = (long)((now - _lastRefill) / period);
                if (periods > 0)
                {
                    _tokens = Math.Min(capacity, _tokens + periods * tokensPerPeriod);
                    _lastRefill += period * periods;
                }

                if (_tokens < 1)
                {
                    return false;
                }

                _tokens -= 1;
                return true;
            }
        }
    }
}
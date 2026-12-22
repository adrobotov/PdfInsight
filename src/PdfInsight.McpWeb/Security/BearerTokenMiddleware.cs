using System.Text;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;

namespace PdfInsight.McpWeb.Security;

/// <summary>
/// Enforces a shared-secret bearer token on the MCP endpoint when
/// <see cref="WebSecurityOptions.AuthenticationEnabled"/> is true.
///
/// The <c>/health</c> endpoint is deliberately left open so container healthchecks
/// and load balancers can probe it without the token. Only <c>/mcp</c> (and any future
/// non-health endpoint) is gated. Comparison of the supplied token against the expected
/// one is constant-time to avoid leaking the secret through response timing.
/// </summary>
public sealed class BearerTokenMiddleware
{
    private readonly RequestDelegate _next;
    private readonly byte[] _expected;

    public BearerTokenMiddleware(RequestDelegate next, WebSecurityOptions options)
    {
        _next = next;
        _expected = Encoding.UTF8.GetBytes(options.ApiKey ?? string.Empty);
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // Gate everything except the health probe.
        if (!context.Request.Path.StartsWithSegments("/health"))
        {
            if (!TryReadBearerToken(context, out var token) || !MatchesExpected(token))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.Headers["WWW-Authenticate"] = "Bearer";
                await context.Response.WriteAsync("Unauthorized: missing or invalid bearer token.").ConfigureAwait(false);
                return;
            }
        }

        await _next(context).ConfigureAwait(false);
    }

    private static bool TryReadBearerToken(HttpContext context, out string token)
    {
        token = string.Empty;
        var header = context.Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(header))
        {
            return false;
        }

        const string prefix = "Bearer ";
        if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        token = header[prefix.Length..].Trim();
        return token.Length > 0;
    }

    private bool MatchesExpected(string token)
    {
        var actual = Encoding.UTF8.GetBytes(token);
        if (actual.Length != _expected.Length || _expected.Length == 0)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(actual, _expected);
    }
}

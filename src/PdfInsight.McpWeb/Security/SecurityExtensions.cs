using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace PdfInsight.McpWeb.Security;

/// <summary>
/// Wires the opt-in transport security (bearer token, CORS, HTTPS redirect) for the
/// HTTP MCP host. Everything is driven by <see cref="WebSecurityOptions"/> so it can be
/// turned on per deployment without recompiling.
/// </summary>
public static class SecurityExtensions
{
    /// <summary>Name of the CORS policy registered when origins are configured.</summary>
    public const string CorsPolicyName = "pdfinsight";

    /// <summary>
    /// Registers the CORS policy and HTTPS-redirect options described by <paramref name="security"/>.
    /// Safe to call always: when nothing is configured it registers no policy and no redirect.
    /// </summary>
    public static IServiceCollection AddPdfInsightWebSecurity(this IServiceCollection services, WebSecurityOptions security)
    {
        // Expose the options as a singleton so the bearer middleware can resolve them.
        services.AddSingleton(security);

        services.AddCors(options =>
        {
            // Ignore blank entries so an empty env override (e.g. PDFINSIGHT_Security__AllowedCorsOrigins__0=)
            // does not accidentally turn CORS on with an invalid origin.
            var origins = security.AllowedCorsOrigins
                .Where(o => !string.IsNullOrWhiteSpace(o))
                .Select(o => o.Trim())
                .ToArray();

            if (origins.Length == 0)
            {
                return;
            }

            options.AddPolicy(CorsPolicyName, policy =>
            {
                if (origins.Any(o => o == "*"))
                {
                    policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
                }
                else
                {
                    policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
                }
            });
        });

        if (security.RequireHttps)
        {
            // UseHttpsRedirection reads the HTTPS port from here when Kestrel has no
            // explicit HTTPS endpoint (e.g. TLS terminated by a fronting proxy).
            services.AddHttpsRedirection(options => options.HttpsPort = security.HttpsPort);
        }

        return services;
    }

    /// <summary>
    /// Adds the security middleware to the request pipeline. Order matters: HTTPS redirect
    /// first, then CORS (so preflight is not redirected away), then bearer auth, then endpoints.
    /// </summary>
    public static IApplicationBuilder UsePdfInsightWebSecurity(this IApplicationBuilder app)
    {
        var security = app.ApplicationServices.GetRequiredService<WebSecurityOptions>();

        if (security.RequireHttps)
        {
            app.UseHttpsRedirection();
        }

        if (security.CorsEnabled)
        {
            app.UseCors(CorsPolicyName);
        }

        if (security.AuthenticationEnabled)
        {
            app.UseMiddleware<BearerTokenMiddleware>();
        }

        return app;
    }
}

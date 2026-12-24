using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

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
    /// Binds <see cref="WebSecurityOptions"/> from <paramref name="securitySection"/> and wires
    /// the CORS policy and HTTPS-redirect options from those bound values. Safe to call always:
    /// when nothing is configured no policy and no redirect are added.
    /// </summary>
    public static IServiceCollection AddPdfInsightWebSecurity(
        this IServiceCollection services,
        IConfiguration securitySection)
    {
        services.AddOptions<WebSecurityOptions>()
            .Bind(securitySection)
            .Validate(o => o.HttpsPort is > 0 and <= 65535, "Security:HttpsPort must be between 1 and 65535.")
            .Validate(o => o.ApiKey is null || o.ApiKey.Length >= 8,
                "Security:ApiKey must be at least 8 characters when set.")
            .Validate(o => !o.AuthenticationEnabled || o.AllowedCorsOrigins.All(origin => origin != "*"),
                "Security:AllowedCorsOrigins must not contain '*' when Security:ApiKey is set.")
            .ValidateOnStart();

        // Resolved lazily from IOptions so every configuration source (including
        // host/test overrides applied during Build) is taken into account.
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<WebSecurityOptions>>().Value);

        services.AddCors();
        services.AddSingleton<IConfigureOptions<CorsOptions>, ConfigureCorsFromSecurity>();

        services.AddHttpsRedirection(_ => { });
        services.AddSingleton<IConfigureOptions<HttpsRedirectionOptions>, ConfigureHttpsRedirectionFromSecurity>();

        return services;
    }

    private sealed class ConfigureCorsFromSecurity(IOptions<WebSecurityOptions> security)
        : IConfigureOptions<CorsOptions>
    {
        public void Configure(CorsOptions options)
        {
            // Ignore blank entries so an empty env override (e.g. PDFINSIGHT_Security__AllowedCorsOrigins__0=)
            // does not accidentally turn CORS on with an invalid origin.
            var origins = security.Value.AllowedCorsOrigins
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
        }
    }

    private sealed class ConfigureHttpsRedirectionFromSecurity(IOptions<WebSecurityOptions> security)
        : IConfigureOptions<HttpsRedirectionOptions>
    {
        public void Configure(HttpsRedirectionOptions options)
        {
            if (security.Value.RequireHttps)
            {
                // UseHttpsRedirection reads the HTTPS port from here when Kestrel has no
                // explicit HTTPS endpoint (e.g. TLS terminated by a fronting proxy).
                options.HttpsPort = security.Value.HttpsPort;
            }
        }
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

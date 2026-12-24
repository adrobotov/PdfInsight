namespace PdfInsight.McpWeb.Security;

/// <summary>
/// Transport-level security options for the HTTP (streamable MCP) host.
/// Bound from the "Security" configuration section and overridable through the
/// PDFINSIGHT_Security__* environment variables (see docs/configuration.md).
///
/// All knobs default to the safe-for-local-development values, so an out-of-the-box
/// run keeps working exactly as before: no auth, no CORS, no HTTPS redirect. Enabling
/// them is opt-in via configuration, which keeps the stdio transport and the existing
/// tests unaffected.
/// </summary>
public sealed class WebSecurityOptions
{
    /// <summary>
    /// Bearer token required on the <c>/mcp</c> endpoint. When null/empty, authentication
    /// is disabled (any client may call the tools). Set this for any non-local deployment;
    /// clients send it as <c>Authorization: Bearer &lt;token&gt;</c>.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// When true, HTTP requests are redirected to HTTPS (307). Only enable this when the
    /// host actually terminates TLS (Kestrel HTTPS endpoint or a fronting reverse-proxy),
    /// otherwise clients would be redirected to a port nothing listens on.
    /// </summary>
    public bool RequireHttps { get; set; }

    /// <summary>Port used as the HTTPS target of the redirect. Default 7107.</summary>
    public int HttpsPort { get; set; } = 7107;

    /// <summary>
    /// When true, startup fails if the host runs in Production without
    /// <see cref="ApiKey"/>. Guards against accidentally exposing /mcp anonymously.
    /// </summary>
    public bool RequireApiKey { get; set; }

    /// <summary>
    /// Origins allowed for cross-origin browser clients (CORS). Empty = CORS disabled
    /// (native MCP clients such as Claude Code / Cursor do not need it). Each entry is a
    /// scheme://host[:port] without a trailing slash, or "*" to allow any origin.
    /// </summary>
    public List<string> AllowedCorsOrigins { get; set; } = [];

    /// <summary>True when a bearer token is configured and must be enforced.</summary>
    public bool AuthenticationEnabled => !string.IsNullOrWhiteSpace(ApiKey);

    /// <summary>True when at least one CORS origin is configured.</summary>
    public bool CorsEnabled => AllowedCorsOrigins.Any(o => !string.IsNullOrWhiteSpace(o));
}

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Cache;
using PdfInsight.Core.Fetch;
using PdfInsight.Core.Parsing;
using PdfInsight.Core.Pipeline;
using PdfInsight.Core.Rendering;
using PdfInsight.Core.Routing;
using PdfInsight.Core.Scoring;
using PdfInsight.Core.Security;
using PdfInsight.Core.Vlm;

namespace PdfInsight.McpTools.Hosting;

/// <summary>
/// Shared service registration logic for both stdio and HTTP transports.
/// Eliminates duplication between McpServer and McpWeb composition roots.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers all PdfInsight core services and configures options binding.
    /// </summary>
    public static IServiceCollection AddPdfInsightCore(this IServiceCollection services, IConfiguration configuration)
    {
        // Bind options from configuration sections and validate them at startup so a
        // misconfiguration fails fast with a clear message instead of at the first request.
        services.AddOptions<ScoringOptions>()
            .Bind(configuration.GetSection("Scoring"))
            .Validate(o => o.LowConfidenceThreshold is >= 0 and <= 1,
                "Scoring:LowConfidenceThreshold must be between 0 and 1.")
            .Validate(o => o.DigitRatioThreshold is >= 0 and <= 1,
                "Scoring:DigitRatioThreshold must be between 0 and 1.")
            .Validate(o => o.SpecialCharRatioThreshold is >= 0 and <= 1,
                "Scoring:SpecialCharRatioThreshold must be between 0 and 1.")
            .Validate(o => o.FragmentedWordLength > 0,
                "Scoring:FragmentedWordLength must be greater than 0.")
            .ValidateOnStart();

        services.AddOptions<RouterOptions>()
            .Bind(configuration.GetSection("Routing"))
            .Validate(o => o.MinTextChars >= 0,
                "Routing:MinTextChars must not be negative.")
            .ValidateOnStart();

        services.AddOptions<RenderingOptions>()
            .Bind(configuration.GetSection("Rendering"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.PopplerPath),
                "Rendering:PopplerPath must not be empty.")
            .Validate(o => o.Dpi is >= 36 and <= 600,
                "Rendering:Dpi must be between 36 and 600.")
            .Validate(o => o.TimeoutSeconds > 0,
                "Rendering:TimeoutSeconds must be greater than 0.")
            .Validate(o => o.MaxParallelRender >= 1,
                "Rendering:MaxParallelRender must be at least 1.")
            .Validate(o => o.TempPngMaxFiles >= 1,
                "Rendering:TempPngMaxFiles must be at least 1.")
            .Validate(o => o.TempPngMaxTotalMb > 0,
                "Rendering:TempPngMaxTotalMb must be greater than 0.")
            .Validate(o => o.TempPngTtlHours >= 0,
                "Rendering:TempPngTtlHours must not be negative.")
            .ValidateOnStart();

        services.AddOptions<VlmOptions>()
            .Bind(configuration.GetSection("Vlm"))
            .Validate(o => !string.IsNullOrWhiteSpace(o.BaseUrl),
                "Vlm:BaseUrl must not be empty.")
            .Validate(o => Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out var uri) &&
                           (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
                "Vlm:BaseUrl must be an absolute http or https URL.")
            .Validate(o => o.Temperature >= 0,
                "Vlm:Temperature must not be negative.")
            .Validate(o => o.MaxTokens > 0,
                "Vlm:MaxTokens must be greater than 0.")
            .Validate(o => o.TimeoutSeconds > 0,
                "Vlm:TimeoutSeconds must be greater than 0.")
            .Validate(o => o.HealthTimeoutSeconds > 0,
                "Vlm:HealthTimeoutSeconds must be greater than 0.")
            .Validate(o => o.MaxAttempts >= 1,
                "Vlm:MaxAttempts must be at least 1.")
            .Validate(o => o.RetryDelayMs >= 0,
                "Vlm:RetryDelayMs must not be negative.")
            .Validate(o => o.RetryMaxDelayMs >= 0,
                "Vlm:RetryMaxDelayMs must not be negative.")
            .Validate(o => o.MaxResponseBodyBytes > 0,
                "Vlm:MaxResponseBodyBytes must be greater than 0.")
            .ValidateOnStart();

        services.AddOptions<PipelineOptions>()
            .Bind(configuration.GetSection("Pipeline"))
            .Validate(o => o.MaxParallelVlm >= 1,
                "Pipeline:MaxParallelVlm must be at least 1.")
            .ValidateOnStart();

        services.AddOptions<CacheOptions>()
            .Bind(configuration.GetSection("Cache"))
            .Validate(o => o.MaxSizeMb >= 0,
                "Cache:MaxSizeMb must not be negative.")
            .Validate(o => o.TtlHours >= 0,
                "Cache:TtlHours must not be negative.")
            .ValidateOnStart();

        services.AddOptions<FileAccessOptions>()
            .Bind(configuration.GetSection("FileAccess"))
            .Validate(o => o.AllowedDirectories.All(directory => !string.IsNullOrWhiteSpace(directory)),
                "FileAccess:AllowedDirectories must not contain empty entries.")
            .ValidateOnStart();

        services.AddOptions<FetchOptions>()
            .Bind(configuration.GetSection(FetchOptions.SectionName))
            .Validate(o => o.MaxSizeMb > 0,
                "Fetch:MaxSizeMb must be greater than 0.")
            .Validate(o => o.MaxTotalMb >= 0,
                "Fetch:MaxTotalMb must not be negative.")
            .Validate(o => o.TimeoutSeconds > 0,
                "Fetch:TimeoutSeconds must be greater than 0.")
            .Validate(o => o.TtlHours >= 0,
                "Fetch:TtlHours must not be negative.")
            .ValidateOnStart();

        // Unwrap IOptions<T> for services that take concrete options in constructors.
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<ScoringOptions>>().Value);
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<RouterOptions>>().Value);
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<RenderingOptions>>().Value);
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<VlmOptions>>().Value);
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<PipelineOptions>>().Value);

        // Register core services.
        services.AddSingleton<PdfTextExtractor>();
        services.AddSingleton<PdfStructureExtractor>();
        services.AddSingleton<PageRouter>();
        services.AddSingleton<ConfidenceScorer>();
        services.AddSingleton(sp =>
            new RenderConcurrencyLimiter(sp.GetRequiredService<RenderingOptions>().MaxParallelRender));
        services.AddSingleton<PdfRenderer>();
        services.AddSingleton<IParseCache>(sp =>
            new FileParseCache(sp.GetRequiredService<IOptions<CacheOptions>>().Value));
        services.AddSingleton(sp =>
            new PngCache(sp.GetRequiredService<IOptions<CacheOptions>>().Value));

        // Register file access policy based on configuration.
        services.AddSingleton<IFileAccessPolicy>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<FileAccessOptions>>().Value;
            return options.Enabled
                ? new DirectoryRestrictionFileAccessPolicy(sp.GetRequiredService<IOptions<FileAccessOptions>>())
                : new AllowAllFileAccessPolicy();
        });

        // Register the document structure service (get_document_structure tool).
        services.AddSingleton<DocumentStructureService>();

        // URL downloads for parse_pdf: bounded size and timeout; private/loopback
        // targets are refused unless Fetch:AllowPrivateNetworks is enabled. Redirects
        // are followed by the service itself so each hop can be re-checked.
        services.AddHttpClient<RemoteFetchService>()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
            {
                AllowAutoRedirect = false,
            });

        // 'path'/'url' resolution shared by all document tools.
        services.AddSingleton<PdfSourceResolver>();

        // Register VLM HTTP client with base address from options.
        services.AddHttpClient<VlmClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<VlmOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl);
            // Timeout is owned by VlmClient itself (from Vlm:TimeoutSeconds).
        });

        // Register Ollama HTTP client (different base URL pattern).
        services.AddHttpClient<OllamaVlmEngine>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<VlmOptions>>().Value;
            // Ollama typically runs on port 11434, but allow configuration via BaseUrl.
            var baseUrl = options.Provider.Equals("ollama", StringComparison.OrdinalIgnoreCase)
                ? options.BaseUrl  // Use configured BaseUrl for Ollama
                : "http://127.0.0.1:11434";  // Default Ollama port
            client.BaseAddress = new Uri(baseUrl);
        });

        // SRV-7: the pipeline depends on the abstraction, so an alternative VLM
        // backend can replace VlmClient without touching the services.
        // Select provider based on configuration.
        services.AddSingleton<IVlmEngine>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<VlmOptions>>().Value;
            
            if (options.Provider.Equals("ollama", StringComparison.OrdinalIgnoreCase))
            {
                return sp.GetRequiredService<OllamaVlmEngine>();
            }
            
            // Default: llama-server
            return sp.GetRequiredService<VlmClient>();
        });

        // Register a global VLM concurrency limiter shared across all pipeline operations.
        services.AddSingleton(sp =>
            new VlmConcurrencyLimiter(sp.GetRequiredService<IOptions<PipelineOptions>>().Value.MaxParallelVlm));

        // Register the main pipeline.
        services.AddSingleton<PdfParsePipeline>();

        return services;
    }

    /// <summary>
    /// Configures logging for stdio transport (stdout is reserved for JSON-RPC).
    /// </summary>
    public static ILoggingBuilder AddStdioLogging(this ILoggingBuilder builder, IConfiguration configuration)
    {
        builder.ClearProviders();
        builder.AddConfiguration(configuration.GetSection("Logging:Levels"));
        builder.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
        return builder;
    }
}

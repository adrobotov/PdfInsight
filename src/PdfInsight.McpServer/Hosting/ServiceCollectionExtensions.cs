using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Cache;
using PdfInsight.Core.Parsing;
using PdfInsight.Core.Pipeline;
using PdfInsight.Core.Rendering;
using PdfInsight.Core.Routing;
using PdfInsight.Core.Scoring;
using PdfInsight.Core.Security;
using PdfInsight.Core.Vlm;

namespace PdfInsight.McpServer.Hosting;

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
        // Bind options from configuration sections.
        services.Configure<ScoringOptions>(configuration.GetSection("Scoring"));
        services.Configure<RouterOptions>(configuration.GetSection("Routing"));
        services.Configure<RenderingOptions>(configuration.GetSection("Rendering"));
        services.Configure<VlmOptions>(configuration.GetSection("Vlm"));
        services.Configure<PipelineOptions>(configuration.GetSection("Pipeline"));
        services.Configure<CacheOptions>(configuration.GetSection("Cache"));
        services.Configure<FileAccessOptions>(configuration.GetSection("FileAccess"));

        // Unwrap IOptions<T> for services that take concrete options in constructors.
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<ScoringOptions>>().Value);
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<RouterOptions>>().Value);
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<RenderingOptions>>().Value);
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<VlmOptions>>().Value);
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<PipelineOptions>>().Value);

        // Register core services.
        services.AddSingleton<PdfTextExtractor>();
        services.AddSingleton<PageRouter>();
        services.AddSingleton<ConfidenceScorer>();
        services.AddSingleton<PdfRenderer>();
        services.AddSingleton<IParseCache>(sp =>
            new FileParseCache(sp.GetRequiredService<IOptions<CacheOptions>>().Value));

        // Register file access policy based on configuration.
        services.AddSingleton<IFileAccessPolicy>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<FileAccessOptions>>().Value;
            return options.Enabled
                ? new DirectoryRestrictionFileAccessPolicy(sp.GetRequiredService<IOptions<FileAccessOptions>>())
                : new AllowAllFileAccessPolicy();
        });

        // Register VLM HTTP client with base address from options.
        services.AddHttpClient<VlmClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<VlmOptions>>().Value;
            client.BaseAddress = new Uri(options.BaseUrl);
            // Timeout is owned by VlmClient itself (from Vlm:TimeoutSeconds).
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
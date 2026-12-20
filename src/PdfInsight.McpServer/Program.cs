using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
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

var builder = Host.CreateApplicationBuilder(args);

// The stdio transport owns stdout: console logging would corrupt the JSON-RPC stream.
// Diagnostics are routed to stderr instead, which MCP clients may surface but never parse.
builder.Logging.ClearProviders();
builder.Logging.AddConfiguration(builder.Configuration.GetSection("Logging:Levels"));
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);

var configuration = builder.Configuration;
configuration.AddJsonFile(
    Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
    optional: true,
    reloadOnChange: false);
configuration.AddEnvironmentVariables("PDFINSIGHT_");

builder.Services.Configure<ScoringOptions>(configuration.GetSection("Scoring"));
builder.Services.Configure<RouterOptions>(configuration.GetSection("Routing"));
builder.Services.Configure<RenderingOptions>(configuration.GetSection("Rendering"));
builder.Services.Configure<VlmOptions>(configuration.GetSection("Vlm"));
builder.Services.Configure<PipelineOptions>(configuration.GetSection("Pipeline"));
builder.Services.Configure<CacheOptions>(configuration.GetSection("Cache"));
builder.Services.Configure<FileAccessOptions>(configuration.GetSection("FileAccess"));

// Services take the concrete options objects in their constructors, so unwrap
// IOptions<T> into the container as well.
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<ScoringOptions>>().Value);
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<RouterOptions>>().Value);
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<RenderingOptions>>().Value);
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<VlmOptions>>().Value);
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<PipelineOptions>>().Value);

builder.Services.AddSingleton<PdfTextExtractor>();
builder.Services.AddSingleton<PageRouter>();
builder.Services.AddSingleton<ConfidenceScorer>();
builder.Services.AddSingleton<PdfRenderer>();
builder.Services.AddSingleton<IParseCache>(sp =>
    new FileParseCache(sp.GetRequiredService<IOptions<CacheOptions>>().Value));

// Register file access policy: use the restrictive policy if enabled, otherwise allow all.
builder.Services.AddSingleton<IFileAccessPolicy>(sp =>
{
    var options = sp.GetRequiredService<IOptions<FileAccessOptions>>().Value;
    return options.Enabled
        ? new DirectoryRestrictionFileAccessPolicy(sp.GetRequiredService<IOptions<FileAccessOptions>>())
        : new AllowAllFileAccessPolicy();
});

builder.Services.AddHttpClient<VlmClient>((sp, client) =>
{
    var options = sp.GetRequiredService<IOptions<VlmOptions>>().Value;
    client.BaseAddress = new Uri(options.BaseUrl);
    // Timeout is owned by VlmClient itself (from Vlm:TimeoutSeconds) so manual
    // composition roots get the same deadline as the host.
});

builder.Services.AddSingleton<PdfParsePipeline>();

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
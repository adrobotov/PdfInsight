using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using PdfInsight.Core.Vlm;
using PdfInsight.McpServer.Hosting;

var builder = Host.CreateApplicationBuilder(args);

// The stdio transport owns stdout: console logging would corrupt the JSON-RPC stream.
// Diagnostics are routed to stderr instead, which MCP clients may surface but never parse.
builder.Logging.AddStdioLogging(builder.Configuration);

var configuration = builder.Configuration;
configuration.AddJsonFile(
    Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
    optional: true,
    reloadOnChange: false);
configuration.AddEnvironmentVariables("PDFINSIGHT_");

// Register all core services using shared extension.
builder.Services.AddPdfInsightCore(configuration);

// Validate VLM options at startup so misconfiguration fails fast instead of at first request.
builder.Services.AddOptions<VlmOptions>()
    .Validate(options => !string.IsNullOrWhiteSpace(options.BaseUrl), "Vlm:BaseUrl must not be empty.")
    .ValidateOnStart();

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
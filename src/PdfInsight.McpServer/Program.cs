using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PdfInsight.McpTools.Hosting;

var builder = Host.CreateApplicationBuilder(args);

// The stdio transport owns stdout: console logging would corrupt the JSON-RPC stream.
// Diagnostics are routed to stderr instead, which MCP clients may surface but never parse.
builder.Logging.AddStdioLogging(builder.Configuration);

var configuration = builder.Configuration;
configuration.AddJsonFile(
    Path.Combine(AppContext.BaseDirectory, "appsettings.shared.json"),
    optional: true,
    reloadOnChange: false);
configuration.AddJsonFile(
    Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
    optional: true,
    reloadOnChange: false);
configuration.AddEnvironmentVariables("PDFINSIGHT_");

// Register all core services using shared extension.
builder.Services.AddPdfInsightCore(configuration);

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly(
        typeof(PdfInsight.McpTools.Tools.ParsePdfTool).Assembly,
        PdfInsight.McpTools.ToolJson.ParameterOptions)
    .WithResourcesFromAssembly(
        typeof(PdfInsight.McpTools.Resources.CachedParseResultResource).Assembly);

await builder.Build().RunAsync();
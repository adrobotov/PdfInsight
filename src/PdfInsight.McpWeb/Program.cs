using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ModelContextProtocol.Server;
using PdfInsight.McpServer.Hosting;

// PdfInsight.McpWeb — транспортная обёртка над PdfInsight.McpServer.
//
// Сам MCP-сервер (stdio-приложение) поднимает свой хост и owns весь пайплайн.
// Здесь те же инструменты (ParsePdfTool, InspectRegionTool, DiffEnginesTool)
// подключаются к ASP.NET Core и отдаются по HTTP-транспорту MCP, чтобы их можно
// было использовать удалённо (streamable HTTP). Логика не дублируется: тянется
// та же сборка PdfInsight.McpServer, отсюда и WithToolsFromAssembly.

var builder = WebApplication.CreateBuilder(args);

// 1. Конфигурация: appsettings.json рядом с бинарником + переменные окружения
//    с префиксом PDFINSIGHT_ (те же правила, что и у stdio-сервера).
var configuration = builder.Configuration;
configuration.AddJsonFile(
    Path.Combine(AppContext.BaseDirectory, "appsettings.json"),
    optional: true,
    reloadOnChange: false);
configuration.AddEnvironmentVariables("PDFINSIGHT_");

// 2. Сервисы using shared extension (eliminates duplication with stdio server).
builder.Services.AddPdfInsightCore(configuration);

// Configure HTTP-specific limits to prevent DoS.
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    // Limit request body size to prevent DoS (default is ~128 MB, reduce to 10 MB).
    options.MultipartBodyLengthLimit = 10 * 1024 * 1024;
});

builder.Services.Configure<KestrelServerOptions>(options =>
{
    // Limit concurrent connections to prevent resource exhaustion.
    options.Limits.MaxConcurrentConnections = 100;
    options.Limits.MaxRequestBodySize = 10 * 1024 * 1024; // 10 MB
});

// Add health checks for observability.
builder.Services.AddHealthChecks();

// 3. MCP-сервер поверх HTTP. Инструменты берутся из той же assembly,
//    что и у stdio-сервера (PdfInsight.McpServer), — отдельной копии нет.
builder.Services
    .AddMcpServer()
    .WithHttpTransport(options => options.Stateless = true)
    .WithToolsFromAssembly(typeof(PdfInsight.McpServer.Tools.ParsePdfTool).Assembly);

var app = builder.Build();

// 4. Эндпоинт MCP по пути /mcp.
app.MapMcp("/mcp");

// 5. Health endpoint for monitoring and load balancers.
app.MapHealthChecks("/health");

app.Run();

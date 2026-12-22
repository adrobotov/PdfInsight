using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using PdfInsight.Core.Vlm;
using PdfInsight.McpServer.Health;
using PdfInsight.McpServer.Hosting;
using PdfInsight.McpWeb.Security;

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

// 1a. Транспортная безопасность (bearer-токен, CORS, HTTPS-редирект). Всё opt-in:
//     по умолчанию выключено, поэтому локальный запуск и тесты не меняются.
//     Секция "Security" в appsettings.json / PDFINSIGHT_Security__* в окружении.
var securityOptions = new WebSecurityOptions();
configuration.GetSection("Security").Bind(securityOptions);
builder.Services.AddPdfInsightWebSecurity(securityOptions);

// 2. Сервисы using shared extension (eliminates duplication with stdio server).
builder.Services.AddPdfInsightCore(configuration);

// Validate VLM options at startup so misconfiguration fails fast instead of at first request.
builder.Services.AddOptions<VlmOptions>()
    .Validate(options => !string.IsNullOrWhiteSpace(options.BaseUrl), "Vlm:BaseUrl must not be empty.")
    .ValidateOnStart();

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

// Graceful shutdown: give in-flight MCP requests time to complete before force-kill.
builder.Services.Configure<HostOptions>(options =>
{
    options.ShutdownTimeout = TimeSpan.FromSeconds(30);
});

// 3. MCP-сервер поверх HTTP. Инструменты берутся из той же assembly,
//    что и у stdio-сервера (PdfInsight.McpServer), — отдельной копии нет.
//
//    Режим stateful (streamable HTTP): сервер выдаёт Mcp-Session-Id на initialize и
//    требует его на последующих запросах, что включает server->client уведомления
//    (logging/progress). Для горизонтального масштабирования за балансировщиком
//    нужна session affinity (sticky sessions) либо общий сторн сессий.
builder.Services
    .AddMcpServer()
    .WithHttpTransport(options => options.Stateless = false)
    .WithToolsFromAssembly(typeof(PdfInsight.McpServer.Tools.ParsePdfTool).Assembly);

// 4. Health checks with real diagnostics: VLM reachability and Poppler availability.
builder.Services.AddHealthChecks()
    .AddCheck<VlmHealthCheck>("vlm", tags: ["ready"])
    .AddCheck<PopplerHealthCheck>("poppler", tags: ["ready"]);

// JSON console logging for structured log aggregation in containerised deployments.
builder.Logging.AddJsonConsole(options =>
{
    options.IncludeScopes = true;
    options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    options.UseUtcTimestamp = true;
});

var app = builder.Build();

// 5. Транспортная безопасность: HTTPS-редирект → CORS → bearer-токен на /mcp.
//    Эндпоинт /health остаётся открытым для healthcheck/балансировщика.
app.UsePdfInsightWebSecurity();

// 6. Эндпоинт MCP по пути /mcp.
app.MapMcp("/mcp");

// 7. Health endpoint for monitoring and load balancers.
app.MapHealthChecks("/health");

app.Run();

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using ModelContextProtocol.AspNetCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using PdfInsight.McpTools.Health;
using PdfInsight.McpTools.Hosting;
using PdfInsight.McpWeb.Mcp;
using PdfInsight.McpWeb.Observability;
using PdfInsight.McpWeb.Security;
using PdfInsight.McpWeb.Uploads;
using PdfInsight.McpWeb.Jobs;

// PdfInsight.McpWeb — транспортная обёртка над PdfInsight.McpServer.
//
// Сам MCP-сервер (stdio-приложение) поднимает свой хост и owns весь пайплайн.
// Здесь те же инструменты (ParsePdfTool, InspectRegionTool, DiffEnginesTool)
// подключаются к ASP.NET Core и отдаются по HTTP-транспорту MCP, чтобы их можно
// было использовать удалённо (streamable HTTP). Логика не дублируется: тянется
// та же сборка PdfInsight.McpServer, отсюда и WithToolsFromAssembly.

var builder = WebApplication.CreateBuilder(args);

// 1. Конфигурация: общие секции из appsettings.shared.json (единый источник для
//    stdio и HTTP-хостов) + транспортные секции из appsettings.json рядом с
//    бинарником + переменные окружения с префиксом PDFINSIGHT_ (те же правила,
//    что и у stdio-сервера).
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

// 1a. Транспортная безопасность (bearer-токен, CORS, HTTPS-редирект). Всё opt-in:
//     по умолчанию выключено, поэтому локальный запуск и тесты не меняются.
//     Секция "Security" в appsettings.json / PDFINSIGHT_Security__* в окружении.
builder.Services.AddPdfInsightWebSecurity(configuration.GetSection("Security"));

// 1b. Rate limiting на /mcp (token bucket на IP/ключ). По умолчанию выключен.
builder.Services.AddOptions<RateLimitOptions>()
    .Bind(configuration.GetSection("RateLimit"))
    .Validate(o => o.TokenLimit > 0, "RateLimit:TokenLimit must be greater than 0.")
    .Validate(o => o.TokensPerPeriod > 0, "RateLimit:TokensPerPeriod must be greater than 0.")
    .Validate(o => o.ReplenishmentPeriodSeconds > 0,
        "RateLimit:ReplenishmentPeriodSeconds must be greater than 0.")
    .ValidateOnStart();

// 1c. Наблюдаемость: correlation id, аудит-лог HTTP-запросов, /metrics.
builder.Services.AddPdfInsightObservability();

// 1d. WEB-9: таймаут выполнения MCP-запроса и лимит одновременных сессий.
builder.Services.Configure<McpRequestLimitsOptions>(
    configuration.GetSection(McpRequestLimitsOptions.SectionName));

// 2. Сервисы using shared extension (eliminates duplication with stdio server).
builder.Services.AddPdfInsightCore(configuration);

// 2a. WEB-7: HTTP upload of PDFs into a temporary store (bounded by size and TTL).
builder.Services.Configure<UploadOptions>(configuration.GetSection(UploadOptions.SectionName));
builder.Services.AddSingleton<UploadStore>();

// 2b. Asynchronous job processing for large documents (stage 9).
builder.Services.Configure<JobStoreOptions>(configuration.GetSection(JobStoreOptions.SectionName));
builder.Services.AddSingleton<IJobStore, InMemoryJobStore>();
builder.Services.AddSingleton<JobService>();

// Configure HTTP-specific limits to prevent DoS. The body must fit the largest
// allowed upload plus multipart overhead (WEB-8: single source, UploadOptions).
builder.Services.AddSingleton<IConfigureOptions<FormOptions>, UploadFormOptions>();
builder.Services.AddSingleton<IConfigureOptions<KestrelServerOptions>, UploadKestrelOptions>();

// Graceful shutdown: give in-flight MCP requests time to complete before force-kill.
builder.Services.Configure<HostOptions>(options =>
{
    options.ShutdownTimeout = TimeSpan.FromSeconds(30);
});

// 3. MCP-сервер поверх HTTP. Инструменты берутся из той же assembly,
//    что и у stdio-сервера (PdfInsight.McpServer), — отдельной копии нет.
//
//    Режим транспорта настраивается секцией "Mcp": Stateless=true отключает сессии
//    (каждый запрос самодостаточен, удобно за балансировщиком без sticky sessions),
//    Stateless=false (по умолчанию) включает stateful streamable HTTP с Mcp-Session-Id
//    и server->client уведомлениями (logging/progress).
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly(
        typeof(PdfInsight.McpTools.Tools.ParsePdfTool).Assembly,
        PdfInsight.McpTools.ToolJson.ParameterOptions)
    .WithResourcesFromAssembly(
        typeof(PdfInsight.McpTools.Resources.CachedParseResultResource).Assembly);

// Read the transport mode lazily: configuration overrides applied by the host builder
// (including WebApplicationFactory in tests) are only visible once options are resolved.
builder.Services.Configure<HttpServerTransportOptions>(options =>
    options.SessionMode = builder.Configuration.GetValue("Mcp:Stateless", false)
        ? HttpServerSessionMode.Stateless
        : HttpServerSessionMode.Stateful);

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
var securityOptions = app.Services.GetRequiredService<IOptions<WebSecurityOptions>>().Value;

// 4a. Production guard: an anonymous /mcp in Production is almost always a mistake.
if (app.Environment.IsProduction())
{
    if (securityOptions.RequireApiKey && !securityOptions.AuthenticationEnabled)
    {
        throw new InvalidOperationException(
            "Security:RequireApiKey is enabled but Security:ApiKey is not configured.");
    }

    if (!securityOptions.AuthenticationEnabled)
    {
        app.Logger.LogWarning(
            "Security:ApiKey is not configured; /mcp is accessible without authentication in Production.");
    }
}

// 5. Наблюдаемость и защита: correlation id/метрики → rate limit → HTTPS/CORS/auth →
//    таймаут MCP-запроса → лимит сессий. Эндпоинты /health* и /metrics остаются открытыми.
app.UsePdfInsightObservability();
app.UseMiddleware<RateLimitMiddleware>();
app.UsePdfInsightWebSecurity();
app.UseMiddleware<McpRequestTimeoutMiddleware>();
app.UseMiddleware<McpSessionLimitMiddleware>();

// 6. Эндпоинт MCP по пути /mcp.
app.MapMcp("/mcp");
app.MapPdfInsightMetrics();

// 6a. WEB-7: загрузка PDF по HTTP. multipart/form-data, лимит размера → 413;
//     возвращённый path можно передать в parse_pdf.
var uploadOptions = app.Services.GetRequiredService<IOptions<UploadOptions>>().Value;
app.MapPost("/api/upload", async (HttpRequest request, UploadStore store, CancellationToken cancellationToken) =>
{
    if (!request.HasFormContentType)
    {
        return Results.BadRequest(new { error = "Expected multipart/form-data." });
    }

    Microsoft.AspNetCore.Http.IFormCollection form;
    try
    {
        form = await request.ReadFormAsync(cancellationToken);
    }
    catch (InvalidDataException)
    {
        // A malformed multipart body is a client error, not a server crash.
        return Results.BadRequest(new { error = "Malformed multipart body." });
    }

    var file = form.Files.FirstOrDefault();
    if (file is null || file.Length == 0)
    {
        return Results.BadRequest(new { error = "No file uploaded." });
    }

    try
    {
        var record = await store.SaveAsync(
            file.OpenReadStream(),
            file.FileName,
            uploadOptions.MaxFileSizeMb * 1024L * 1024L,
            cancellationToken);
        return Results.Ok(new { id = record.Id, path = record.Path, size = record.Size });
    }
    catch (UploadTooLargeException ex)
    {
        return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status413PayloadTooLarge);
    }
});

// 7. Liveness — процесс жив (без внешних проверок); readiness — VLM и Poppler.
//    /health оставлен как алиас readiness для обратной совместимости.
app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }));
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
});
app.MapHealthChecks("/health", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
});

app.Run();

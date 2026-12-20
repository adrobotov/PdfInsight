using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using PdfInsight.Core.Cache;
using PdfInsight.Core.Parsing;
using PdfInsight.Core.Pipeline;
using PdfInsight.Core.Rendering;
using PdfInsight.Core.Routing;
using PdfInsight.Core.Scoring;
using PdfInsight.Core.Security;
using PdfInsight.Core.Vlm;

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

// 2. Сервисы. Опции биндятся из конфигурации, а конкретные значения
//    регистрируются в контейнер дополнительно — сервисы ядра принимают
//    их прямо в конструкторе.
builder.Services.Configure<ScoringOptions>(configuration.GetSection("Scoring"));
builder.Services.Configure<RouterOptions>(configuration.GetSection("Routing"));
builder.Services.Configure<RenderingOptions>(configuration.GetSection("Rendering"));
builder.Services.Configure<VlmOptions>(configuration.GetSection("Vlm"));
builder.Services.Configure<PipelineOptions>(configuration.GetSection("Pipeline"));
builder.Services.Configure<CacheOptions>(configuration.GetSection("Cache"));
builder.Services.Configure<FileAccessOptions>(configuration.GetSection("FileAccess"));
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

// 3. MCP-сервер поверх HTTP. Инструменты берутся из той же assembly,
//    что и у stdio-сервера (PdfInsight.McpServer), — отдельной копии нет.
builder.Services
    .AddMcpServer()
    .WithHttpTransport(options => options.Stateless = true)
    .WithToolsFromAssembly(typeof(PdfInsight.McpServer.Tools.ParsePdfTool).Assembly);

var app = builder.Build();

// 4. Эндпоинт MCP по пути /mcp.
app.MapMcp("/mcp");

app.Run();

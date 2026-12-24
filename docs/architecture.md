# Архитектура

## Проекты решения

Решение собирается файлом `PdfInsight.slnx` (новый формат solution в .NET). Все
проекты на `net10.0`.

```
PdfInsight.slnx
├── src/
│   ├── PdfInsight.Core/            библиотека — ядро (без MCP и ASP.NET)
│   ├── PdfInsight.McpServer/       exe — stdio-транспорт MCP
│   └── PdfInsight.McpWeb/          web — HTTP-транспорт MCP (обёртка над McpServer)
└── tests/
    ├── PdfInsight.Tests/           xunit — тесты ядра (235)
    ├── PdfInsight.Tests.Common/    библиотека — общие хелперы тестов
    ├── PdfInsight.McpServer.Tests/ xunit — тесты инструментов (51)
    ├── PdfInsight.McpWeb.Tests/    xunit — тесты HTTP-хоста (45)
    └── PdfInsight.Extract.Tests/   xunit — тесты CLI extract-book (18)
```

| Проект | Тип | Зависит от | Назначение |
|---|---|---|---|
| `PdfInsight.Core` | библиотека | PdfPig | Парсинг, растеризация, скоринг, сравнение, клиент к VLM |
| `PdfInsight.McpServer` | exe | Core, ModelContextProtocol | stdio-сервер: `WithStdioServerTransport()` |
| `PdfInsight.McpWeb` | web | Core, McpServer, ModelContextProtocol.AspNetCore | HTTP-сервер: `WithHttpTransport()` |

Ключевой принцип: **вся доменная логика живёт в `Core`**. Оба транспорта — тонкие
обёртки, которые только подключают инструменты к своему транспорту и настраивают
DI. Поэтому `McpWeb` не переписывает логику, а ссылается на сборку `McpServer`:

```csharp
builder.Services
    .AddMcpServer()
    .WithHttpTransport(options => options.Stateless = false)   // stateful: сервер выдаёт Mcp-Session-Id
    .WithToolsFromAssembly(typeof(PdfInsight.McpServer.Tools.ParsePdfTool).Assembly);
```

## Слои ядра (PdfInsight.Core)

```
                    ┌─────────────────────────────────────────┐
                    │           PdfParsePipeline              │  ← точка входа
                    └─────────────────────────────────────────┘
                       │          │           │          │
          ┌────────────┘          │           │          └────────────┐
          ▼                       ▼           ▼                       ▼
   PdfTextExtractor         PageRouter   ConfidenceScorer        VlmClient
   (PdfPig: текст)       (text/scanned/  (эвристика 0..1)     (HTTP к
          │                mixed)          по блокам)         llama-server)
          ▼                       │           │                       │
    BlockBuilder   ───────────────┴───────────┴───────────────────────┘
    (сборка слов в блоки)                     │
          ▼                                   ▼
   MarkdownRenderer                       PdfRenderer
   (блоки → markdown)                      (pdftoppm → PNG)
```

| Класс | Ответственность |
|---|---|
| `PdfTextExtractor` | Открывает PDF через PdfPig, достаёт слова с геометрическими координатами |
| `PdfStructureExtractor` | Достаёт закладки, ссылки, аннотации и изображения (`get_document_structure`) |
| `BlockBuilder` | Группирует слова в строки и блоки только по геометрии (без словаря) |
| `PageRouter` | Классифицирует страницу: `Text` / `Scanned` / `Mixed` |
| `ConfidenceScorer` | Эвристика 0..1: digit_garbage, special_chars, fragmented, overlap, garbled_words |
| `PdfRenderer` | Растеризует страницу/область через внешний `pdftoppm` (Poppler) |
| `VlmClient` | HTTP-клиент к OpenAI-совместимому `/v1/chat/completions` llama-server |
| `TextComparer` | Токенный Левенштейн для сравнения text-layer и VLM (`diff_engines`) |
| `FileParseCache` | Кэш результатов разбора на диске (ключ: path+mtime+size+mode+pages) |
| `PdfParsePipeline` | Оркестрирует разбор, `inspect_region` и `diff_engines` |
| `DocumentStructureService` | Точка входа `get_document_structure` (политика доступа + `PdfStructureExtractor`) |

## Поток данных

### `parse_pdf` (mode = `fast`)

```
PDF → PdfTextExtractor → BlockBuilder → ConfidenceScorer → MarkdownRenderer → ответ
```

VLM не вызывается. Страницы с малым числом символов помечаются `Scanned`, их текст
пустой; блоки с низкой уверенностью попадают в `low_confidence_blocks`.

### `parse_pdf` (mode = `hybrid`)

То же, плюс для `Scanned`-страниц и страниц с `low_confidence_blocks` вызываются
`PdfRenderer` → `VlmClient`. Если VLM недоступен — тихий откат к текстовому слою.

### `parse_pdf` (mode = `vlm`)

```
PDF → PdfRenderer (pdftoppm) → VlmClient → markdown
```

Текстовый слой для вычитки не используется: каждая страница рендерится целиком и
читается моделью (`VlmPrompts.Page`), блоки и `low_confidence_blocks` пустые.
Требует `Vlm:Enabled=true` (иначе режим отклоняется с `invalid_operation`); если
VLM недоступен, все страницы помечаются ошибкой — отката к текстовому слою нет.

### `inspect_region`

```
PDF + bbox → PdfRenderer (pdftoppm crop) → PNG → VlmClient → markdown
```

### `diff_engines`

На каждую страницу два прохода (текстовый слой и VLM по картинке), затем
`TextComparer.Align` → `similarity` и `verdict`.

### `get_document_structure`

```
PDF → PdfStructureExtractor (PdfPig: outline, links, annotations, images) → ответ
```

VLM не вызывается; страницы для ссылок/аннотаций/изображений можно ограничить
параметром `pages`, закладки отдаются по всему документу.

## Транспорт и сериализация

- **stdio** (`McpServer`):stdout занят под JSON-RPC, поэтому логи принудительно
  уводятся в stderr (`LogToStandardErrorThreshold = Trace`).
- **HTTP** (`McpWeb`): stateful streamable-HTTP — сервер выдаёт `Mcp-Session-Id` на `initialize`, а клиент несёт его в последующих запросах (за балансировщиком нужна session affinity).
- JSON-контракт инструментов задаётся в `ToolJson.cs`: snake_case, enum как строки,
  null пропускаются. Ошибки возвращаются как `isError: true` с внятным текстом
  (`ToolResult.Describe`), а не как безликое «An error occurred».

## Почему тесты разбиты на проекты

`PdfInsight.Tests` намеренно **не** ссылается на серверные проекты. Запущенный
MCP-сервер держит `PdfInsight.Core.dll` в своём `bin`; если тестовый проект тянул
серверный, сборка падала с MSB3027 на копировании DLL. Поэтому тесты инструментов
вынесены в отдельные проекты (`McpServer.Tests`, `McpWeb.Tests`), а общие хелперы
собраны в `Tests.Common`. Не добавляйте ссылку серверного проекта обратно в
`PdfInsight.Tests`.

У `McpWeb` есть дополнительная тонкость: он ссылается на `McpServer`, у которого
свой `appsettings.json` с `CopyToOutputDirectory`. При `publish` возникает конфликт
`NETSDK1152` — он решается target'ом `_ExcludeServerAppSettings` в
`PdfInsight.McpWeb.csproj`.

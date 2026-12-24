# Использование сервисов

Здесь — как подключить MCP-клиент и как дёргать четыре инструмента.

## Подключение клиента

### VS Code

`.vscode/mcp.json` уже в репозитории (stdio-вариант):

```json
{
  "servers": {
    "pdfinsight": {
      "type": "stdio",
      "command": "dotnet",
      "args": [
        "run",
        "--project", "D:/Projects/AI/MCPserver01/src/PdfInsight.McpServer/PdfInsight.McpServer.csproj",
        "--no-build", "-c", "Debug"
      ]
    }
  }
}
```

### Claude Code

stdio:

```powershell
claude mcp add pdfinsight -- dotnet run --project D:/Projects/AI/MCPserver01/src/PdfInsight.McpServer --no-build -c Debug
```

HTTP (если поднят `McpWeb` или Docker-стек):

```powershell
claude mcp add --transport http pdfinsight http://localhost:5198/mcp
```

### Cursor

`~/.cursor/mcp.json` (или `.cursor/mcp.json` в проекте) — тот же блок `servers`.

> В `args` пишите путь **прямыми слэшами** (`D:/Projects/...`) — в JSON двойной
> бэкслэш требует экранирования и легко ломает запрос.

### MCP Inspector (отладка)

```powershell
# stdio
npx @modelcontextprotocol/inspector dotnet run --project src/PdfInsight.McpServer

# HTTP — укажите URL сервера в интерфейсе Inspector
npx @modelcontextprotocol/inspector
```

### Безопасность HTTP-транспорта

Когда у `McpWeb` задан `Security:ApiKey`, каждый запрос к `/mcp` должен нести
заголовок `Authorization: Bearer <токен>`; иначе сервер ответит `401`. Эндпоинты
`/health/live`, `/health/ready` и `/health` при этом открыты — их опрашивают
healthcheck и балансировщики. В `Production` можно включить
`Security:RequireApiKey=true`, чтобы сервер отказывался стартовать без ключа.

- клиенты с поддержкой произвольных заголовков шлют `Authorization: Bearer ...`;
- `extract-book` принимает `--api-key` или переменную `PDFINSIGHT_API_KEY`
  (см. [batch-extraction.md](batch-extraction.md)).

> **Удалённый доступ:** путь в аргументах инструмента (`path`) резолвится на
> **сервере**, а не на машине клиента, и должен лежать в одной из
> `FileAccess:AllowedDirectories`. Не выставляйте порт `5198` в интернет без TLS
> и токена — см. [deployment-network.md](deployment-network.md).

### Загрузка PDF по HTTP

`McpWeb` принимает PDF через `POST /api/upload` (`multipart/form-data`, поле
`file`). Сервер сохраняет файл во временное хранилище и возвращает `id`, `path`
и `size`; полученный `path` можно сразу передать в `parse_pdf`:

```bash
curl -F "file=@report.pdf" http://127.0.0.1:5198/api/upload
# {"id":"…","path":"/tmp/pdfinsight-uploads-…/…-report.pdf","size":123456}
```

- `Uploads:MaxFileSizeMb` (по умолчанию 10) — превышение даёт `413`;
  `Uploads:MaxTotalSizeMb` и `Uploads:TtlHours` ограничивают суммарный объём
  временного хранилища и срок жизни файлов.
- `Mcp:RequestTimeoutSeconds` (по умолчанию 600) ограничивает выполнение одного
  MCP-запроса (с запасом на долгий VLM-разбор); по истечении клиент получает
  `504`. `Mcp:MaxConcurrentSessions` и `Mcp:SessionIdleTimeoutSeconds`
  ограничивают число одновременных stateful-сессий (лишние — `503`).

## Инструменты

### parse_pdf

Разбирает PDF: текстовый слой, классификация страниц, скоринг блоков.

```json
{ "path": "D:/docs/report.pdf", "mode": "fast", "pages": "5-20" }
```

Вместо `path` можно передать `url` — абсолютный http(s)-адрес PDF:

```json
{ "url": "https://example.com/report.pdf", "mode": "fast" }
```

- `path` и `url` взаимно исключающие: нужен ровно один из них.
- Файл скачивается в `Fetch:Directory` (по умолчанию `%TEMP%\pdfinsight-fetch`),
  проверяется лимитами `Fetch:MaxSizeMb`/`Fetch:TimeoutSeconds`; loopback и
  приватные адреса запрещены, пока не включён `Fetch:AllowPrivateNetworks`.
- Скачанный файл проверяется `FileAccess`-политикой как обычный путь: при
  `FileAccess:Enabled=true` добавьте каталог `Fetch:Directory` в
  `FileAccess:AllowedDirectories`.
- `mode`: `fast` (только текстовый слой, VLM не нужен), `hybrid` (добавляет
  починку сканов и низкоеуверенных блоков через VLM) или `vlm` (каждая страница
  рендерится и читается только моделью, без текстового слоя).
- `pages`: диапазон `5-20`, список `1,3,7` или пусто = все страницы.
- `include_resource_links` (по умолчанию `true`): в ответ добавляется MCP-ссылка
  `resource_link` на полный результат по `sha1` — см. ниже.

Ответ:

```json
{
  "file": "report.pdf",
  "pages_total": 128,
  "pages": [{
    "page": 5,
    "kind": "text",
    "engine": "text_layer",
    "markdown": "...",
    "confidence": 0.61,
    "blocks": [ ... ],
    "low_confidence_blocks": [
      { "block_index": 3, "bbox": [72.5, 410.0, 320.0, 18.0], "type": "paragraph", "note": "digit_garbage, fragmented" }
    ]
  }],
  "summary": { "pages_ok": 1, "pages_repaired": 0, "pages_failed": 0 }
}
```

`bbox` — `[x, y, w, h]` в PDF-пунктах, начало координат **левый нижний угол**
(система координат PdfPig). Тот же формат принимает `inspect_region`.

**Рабочий цикл:** `parse_pdf` в `fast` → посмотреть `summary` и
`low_confidence_blocks` → для каждого помеченного блока вызвать `inspect_region`
→ собрать ответ.

**Resource links и чтение полного результата.** Если `include_resource_links` не
выключен, ответ `parse_pdf` содержит второй блок `resource_link` вида
`pdfinsight://cached/{sha1}`, где `sha1` — хеш содержимого PDF. Полный результат
(даже когда inline-ответ был урезан `max_chars`/`page_size`) читается через
MCP resources API:

```json
{ "method": "resources/read", "params": { "uri": "pdfinsight://cached/6f2a..." } }
```

Ресурс хранится в кэше (`Cache:Directory`) и живёт столько, сколько живёт запись
кэша (`Cache:TtlHours`).

### inspect_region

Рендерит область страницы и читает её через VLM.

```json
{ "path": "D:/docs/report.pdf", "page": 5, "bbox": [72.5, 410.0, 320.0, 18.0], "dpi": 200 }
```

- `bbox` пустой = вся страница целиком.
- `instruction` — своя формулировка вместо стандартного промпта.
- Вместо `path` можно передать `url` (http/https) — файл скачивается по тем же
  правилам, что и в `parse_pdf`.

Ответ содержит markdown от VLM, имя движка и путь к сохранённому PNG.

### diff_engines

Сравнивает текстовый слой и VLM постранично — независимая проверка того, можно
ли доверять встроенному тексту документа.

```json
{ "path": "D:/docs/report.pdf", "pages": "1-10", "dpi": 150 }
```

На каждую страницу:

- `similarity` 0..1 — токенный Левенштейн;
- `verdict`: `agree` (≥0.9), `partial` (≥0.6), `disagree`, `vlm_only`,
  `text_only`, `error`;
- `missing_in_vlm` / `extra_in_vlm` — какие токены разошлись (до 20 на сторону).

Если llama-server не поднят, инструмент **не падает**: вернёт
`vlm_available: false` и `pages_failed`, а не исключение.
Вместо `path` можно передать `url` (http/https).

### get_document_structure

Читает структурный слой PDF: дерево закладок (outline), гиперссылки, прочие
аннотации и размещённые изображения. VLM не нужен.

```json
{ "path": "D:/docs/report.pdf", "pages": "1-20" }
```

- `pages` — необязательный диапазон для ссылок, аннотаций и изображений;
  закладки всегда отдаются по всему документу.
- Вместо `path` можно передать `url` (http/https).

Ответ:

```json
{
  "file": "report.pdf",
  "pages_total": 128,
  "outline": [
    {
      "title": "Chapter 1",
      "level": 0,
      "page": 1,
      "children": [
        { "title": "Section 1.1", "level": 1, "page": 1, "children": [] }
      ]
    }
  ],
  "links": [
    { "page": 1, "uri": "https://example.com/docs", "text": "Example", "bounds": [72, 690, 218, 30] }
  ],
  "annotations": [
    { "page": 1, "type": "text", "content": "Reviewer note", "name": "Reviewer", "bounds": [300, 690, 20, 20] }
  ],
  "images": [
    { "page": 1, "width_in_samples": 1, "height_in_samples": 1, "bounds": [72, 560, 72, 72] }
  ]
}
```

- `outline[].level` — глубина вложенности (0 у корня), `page` — 1-based номер
  страницы (у внешних закладок вместо `page` может быть `uri` или `file`);
- `links` — гиперссылки (`/Link` с внешним URI), `annotations` — остальные
  аннотации (`/Text`, `/Highlight`, `/Widget`, …); `type` в snake_case;
- `bounds` — `[x, y, w, h]` в PDF-пунктах, как в `parse_pdf`.

## Обработка ошибок

Ошибки инструментов приходят клиенту как `isError: true`. besides the human-readable
text in `content`, the machine-readable contract `{code, message, details}` is returned
in `structuredContent` (snake_case; `details` is present but may be `null`):

```json
{
  "isError": true,
  "content": [{ "type": "text", "text": "File not found: D:/docs/missing.pdf" }],
  "structuredContent": {
    "code": "file_not_found",
    "message": "File not found: D:/docs/missing.pdf",
    "details": "D:/docs/missing.pdf"
  }
}
```

Stable error codes (mapped in `ToolResult.Classify`):

| Ситуация | `code` | `details` |
| --- | --- | --- |
| Нет файла | `file_not_found` | путь к файлу |
| Нет каталога | `not_found` | — |
| Доступ к файлу запрещён политикой | `access_denied` | — |
| Неверный аргумент | `invalid_argument` | имя параметра |
| VLM недоступен | `vlm_unavailable` | — |
| Таймаут VLM/pdftoppm | `timeout` | — |
| Некорректное состояние | `invalid_operation` | — |
| Прочие исключения | `internal_error` | — |

Это не безликое «An error occurred» — маппинг делает `ToolResult.Classify`;
читаемый текст в `content` берётся из того же маппинга.

## Скорость и масштаб

- Полная страница 612×792 pt при 150 DPI ≈ **28 с** на CPU (i5-14400F); на GPU
  (RTX 5060 Ti) заметно быстрее.
- Документ на 100 страниц в `hybrid` — закладывайте ~час на CPU.
- Точечный `inspect_region` почти всегда выгоднее сплошного `hybrid`: гоняйте в
  VLM только блоки из `low_confidence_blocks`.
- `Pipeline:MaxParallelVlm` = 2 по умолчанию; на GPU можно поднять.

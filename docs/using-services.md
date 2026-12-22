# Использование сервисов

Здесь — как подключить MCP-клиент и как дёргать три инструмента.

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
заголовок `Authorization: Bearer <токен>`; иначе сервер ответит `401`. Эндпоинт
`/health` при этом открыт — его опрашивают healthcheck и балансировщики.

- клиенты с поддержкой произвольных заголовков шлют `Authorization: Bearer ...`;
- `extract-book` принимает `--api-key` или переменную `PDFINSIGHT_API_KEY`
  (см. [batch-extraction.md](batch-extraction.md)).

> **Удалённый доступ:** путь в аргументах инструмента (`path`) резолвится на
> **сервере**, а не на машине клиента, и должен лежать в одной из
> `FileAccess:AllowedDirectories`. Не выставляйте порт `5198` в интернет без TLS
> и токена — см. [deployment-network.md](deployment-network.md).

## Инструменты

### parse_pdf

Разбирает PDF: текстовый слой, классификация страниц, скоринг блоков.

```json
{ "path": "D:/docs/report.pdf", "mode": "fast", "pages": "5-20" }
```

- `mode`: `fast` (только текстовый слой, VLM не нужен) или `hybrid` (добавляет
  починку сканов и низкоеуверенных блоков через VLM).
- `pages`: диапазон `5-20`, список `1,3,7` или пусто = все страницы.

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

### inspect_region

Рендерит область страницы и читает её через VLM.

```json
{ "path": "D:/docs/report.pdf", "page": 5, "bbox": [72.5, 410.0, 320.0, 18.0], "dpi": 200 }
```

- `bbox` пустой = вся страница целиком.
- `instruction` — своя формулировка вместо стандартного промпта.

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

## Обработка ошибок

Ошибки инструментов приходят клиенту как `isError: true` с внятным текстом:

| Ситуация | Сообщение |
|---|---|
| Нет файла | `File not found: <path>` |
| Доступ к файлу запрещён политикой | `Access denied: ...` |
| Неверный аргумент | `Invalid argument: <детали>` |
| VLM недоступен | `VLM unavailable: <причина>` |
| Таймаут VLM/pdftoppm | `Timeout: <подробности>` |

Это не безликое «An error occurred» — маппинг делает `ToolResult.Describe`.

## Скорость и масштаб

- Полная страница 612×792 pt при 150 DPI ≈ **28 с** на CPU (i5-14400F); на GPU
  (RTX 5060 Ti) заметно быстрее.
- Документ на 100 страниц в `hybrid` — закладывайте ~час на CPU.
- Точечный `inspect_region` почти всегда выгоднее сплошного `hybrid`: гоняйте в
  VLM только блоки из `low_confidence_blocks`.
- `Pipeline:MaxParallelVlm` = 2 по умолчанию; на GPU можно поднять.

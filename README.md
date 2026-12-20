# PdfInsight

MCP-сервер, который разбирает PDF и **сам сообщает, чему из своего текста не доверяет**.
Обычная обёртка над парсером отдаёт текст как факт; PdfInsight отдаёт текст вместе с
картой уверенности по блокам, чтобы агент точечно перепроверил проблемные места,
а не глотал 300 страниц целиком.

Три инструмента:

| Инструмент | Что делает | Нужен VLM |
|---|---|---|
| `parse_pdf` | Текстовый слой, классификация страниц, скоринг блоков, `low_confidence_blocks` | нет (в режиме `fast`) |
| `inspect_region` | Рендерит область страницы и читает её через VLM | да |
| `diff_engines` | Сравнивает текстовый слой и VLM постранично, даёт `similarity` и `verdict` | да |

## Быстрый старт

Собрать:

```powershell
dotnet build src/PdfInsight.McpServer -c Debug
```

Проверить без клиента — сервер по stdio говорит по JSON-RPC:

```powershell
npx @modelcontextprotocol/inspector dotnet run --project src/PdfInsight.McpServer
```

В Inspector: **Transport Type: STDIO** → **Connect** → вкладка **Tools** → `parse_pdf` →
`path` = абсолютный путь к PDF → **Run**.

## Подключение к клиенту

### VS Code

`.vscode/mcp.json` уже в репозитории:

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

```powershell
claude mcp add pdfinsight -- dotnet run --project D:/Projects/AI/MCPserver01/src/PdfInsight.McpServer --no-build -c Debug
```

### Cursor

`~/.cursor/mcp.json` (или `.cursor/mcp.json` в проекте) — тот же блок `servers`.

> В `args` пишите путь **прямыми слэшами** (`D:/Projects/...`) — в JSON двойной
> бэкслэш требует экранирования и легко ломает запрос.

## Удалённый доступ: PdfInsight.McpWeb

`PdfInsight.McpWeb` — это **транспортная обёртка над `PdfInsight.McpServer`**.
Она поднимает те же три инструмента (`parse_pdf`, `inspect_region`, `diff_engines`),
но отдаёт их не через stdio, а по **HTTP-транспорту MCP** (streamable HTTP) на
эндпоинте `/mcp`. Логика не дублируется: проект ссылается на сборку
`PdfInsight.McpServer` и подключает её инструменты через
`WithToolsFromAssembly`.

Чем отличается от stdio-сервера:

| | `PdfInsight.McpServer` (stdio) | `PdfInsight.McpWeb` (HTTP) |
|---|---|---|
| Транспорт | stdin/stdout (JSON-RPC) | HTTP `POST /mcp` |
| Запуск | `dotnet run --project .../McpServer` | `dotnet run --project .../McpWeb` |
| Доступ | локальный, один клиент | по сети, несколько клиентов |
| Сессия | постоянная (stateful) | stateless — каждый запрос самодостаточен |

Конфигурация общая: тот же `appsettings.json` и те же переменные окружения
с префиксом `PDFINSIGHT_`, что и у stdio-сервера.

### Запуск

```powershell
dotnet run --project src/PdfInsight.McpWeb -c Debug
```

По умолчанию слушает `http://localhost:5198` (см. `Properties/launchSettings.json`);
адрес можно переопределить через `ASPNETCORE_URLS` или `launchSettings`.

### Подключение клиента по HTTP

Клиенты, которые умеют удалённые MCP-серверы (streamable HTTP), подключаются к
`http://localhost:5198/mcp`. Пример для Claude Code:

```powershell
claude mcp add --transport http pdfinsight http://localhost:5198/mcp
```

> HTTP-обёртка полезна, когда сервер нужен нескольким клиентам или с других машин.
> Для одного локального клиента проще stdio-вариант — без сетевого стека и портов.

## Инструменты

### parse_pdf

```json
{ "path": "D:/docs/report.pdf", "mode": "fast", "pages": "5-20" }
```

- `mode`: `fast` (только текстовый слой) или `hybrid` (добавляет починку через VLM).
- `pages`: `5-20`, `1,3,7` или пусто = все страницы.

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

**Рабочий цикл:** `parse_pdf` в `fast` → посмотреть `summary` и `low_confidence_blocks`
→ для каждого помеченного блока вызвать `inspect_region` → собрать ответ.

### inspect_region

```json
{ "path": "D:/docs/report.pdf", "page": 5, "bbox": [72.5, 410.0, 320.0, 18.0], "dpi": 200 }
```

`bbox` пустой = вся страница целиком. `instruction` — своя формулировка вместо
стандартного промпта. Ответ содержит markdown от VLM, имя движка и путь к PNG.

### diff_engines

```json
{ "path": "D:/docs/report.pdf", "pages": "1-10", "dpi": 150 }
```

На каждую страницу — два прохода (текстовый слой и VLM по картинке) и сравнение:

- `similarity` 0..1 — Левенштейн по токенам;
- `verdict`: `agree` (≥0.9), `partial` (≥0.6), `disagree`, `vlm_only`, `text_only`, `error`;
- `missing_in_vlm` / `extra_in_vlm` — какие токены разошлись (до 20 на сторону).

Если llama-server не поднят, инструмент **не падает**: вернёт `vlm_available: false`
и `pages_failed`, а не исключение.

## Настройка

`src/PdfInsight.McpServer/appsettings.json` копируется в выходной каталог — правьте
исходник и пересобирайте. Любое значение переопределяется переменной окружения
с префиксом `PDFINSIGHT_`:

```powershell
$env:PDFINSIGHT_Vlm__BaseUrl = "http://127.0.0.1:8081"
$env:PDFINSIGHT_Rendering__Dpi = "200"
```

Ключевые параметры:

- `Rendering:PopplerPath` — путь к `pdftoppm`. В репозитории зафиксирован
  `C:/msys64/ucrt64/bin/pdftoppm.exe`, потому что в `PATH` первым лежит старая
  версия MiKTeX.
- `Rendering:Dpi` — разрешение для VLM (150 по умолчанию). Таблицы читаются лучше на 200.
- `Scoring:LowConfidenceThreshold` — порог 0.75: ниже него блок попадает в
  `low_confidence_blocks`.
- `Routing:MinTextChars` — 30 непробельных символов; меньше = страница считается сканом.
- `Vlm:BaseUrl` — адрес llama-server.
- `Pipeline:MaxParallelVlm` — 2; на CPU больше не надо, inference упрётся в ядра.

## VLM (llama-server)

Для `fast`-режима VLM не нужен вообще. Для `hybrid`, `inspect_region` и `diff_engines`
нужен локальный llama-server с vision-моделью.

### Что установлено на этой машине

| Компонент | Путь |
|---|---|
| llama-server | `C:\msys64\ucrt64\bin\llama-server.exe` (0.8.0-dev, UCRT64) |
| Модель | `D:\Models\Qwen3-VL-4B\Qwen3VL-4B-Instruct-Q4_K_M.gguf` (2.3 GB) |
| Vision-проектор | `D:\Models\Qwen3-VL-4B\mmproj-Qwen3VL-4B-Instruct-Q8_0.gguf` (432 MB) |
| Скрипт запуска | `tools/start-vlm.bat` |

Модель скачана с [Qwen/Qwen3-VL-4B-Instruct-GGUF](https://huggingface.co/Qwen/Qwen3-VL-4B-Instruct-GGUF).
Сборка llama.cpp **не требуется** — пакет `mingw-w64-ucrt-x86_64-llama.cpp` уже стоит
в MSYS2 UCRT64 и умеет `-mmproj`.

### Запуск

```powershell
tools/start-vlm.bat
```

или вручную:

```powershell
llama-server -m D:\Models\Qwen3-VL-4B\Qwen3VL-4B-Instruct-Q4_K_M.gguf `
  --mmproj D:\Models\Qwen3-VL-4B\mmproj-Qwen3VL-4B-Instruct-Q8_0.gguf `
  --host 127.0.0.1 --port 8080 -ngl 99 --jinja -c 8192 --image-min-tokens 1024
```

Проверить готовность:

```powershell
curl http://127.0.0.1:8080/health
```

### Про GPU

`--list-devices` показывает, что OpenCL-бэкенд **не поддерживает** RTX 5060 Ti в этой
сборке:

```
W ggml_opencl: unsupported GPU 'NVIDIA GeForce RTX 5060 Ti'.
```

Зато Vulkan её видит, поэтому включён offload (`-ngl 99`):

```
Vulkan0: NVIDIA GeForce RTX 5060 Ti (16050 MiB, 15172 MiB free)
```

Если Vulkan по какой-то причине недоступен, уберите `-ngl 99` — модель посчитается
на CPU (i5-14400F), но заметно медленнее.

`--image-min-tokens 1024` добавлен из-за предупреждения самого llama.cpp: Qwen-VL
требует минимум 1024 image-token для корректной работы с привязкой к области
(grounding). Без него на точечных кропах возможны ошибки.

### Скорость

Замер на этой машине: полная страница 612×792 pt при 150 DPI — **~28 с** на запрос
(2104 prompt / 10 completion токенов). Для документа на 100 страниц в `hybrid`
закладывайте примерно час, поэтому точечный `inspect_region` почти всегда
выгоднее сплошного `hybrid`.

Сервер не линкуется в процесс PdfInsight — только HTTP и `HttpClient`, поэтому его
можно держать отдельно и перезапускать независимо.

## Диагностика

Логи идут в **stderr** (stdout занят под JSON-RPC — писать туда логи нельзя).
В Claude Code и Inspector они видны в панели сервера; в консоли:

```powershell
dotnet run --project src/PdfInsight.McpServer 2>&1 | Select-String -Pattern "warn|fail"
```

Ошибки инструментов приходят клиенту как `isError: true` с внятным текстом
(`File not found: ...`, `Invalid argument: Unknown mode 'turbo'...`,
`VLM unavailable: ...`) — не как безликое «An error occurred».

## Тесты и сборка

```powershell
dotnet test                                   # 94 теста в трёх проектах
dotnet build -c Release                        # 0 предупреждений
```

Тесты разбиты на три проекта под `tests/`:

| Проект | Что покрывает | Ссылки |
|---|---|---|
| `PdfInsight.Tests` | Ядро: парсинг, скоринг, сравнение текста, кэш, пайплайн, `PdfRect`, Markdown, VLM-клиент | только `PdfInsight.Core` (через `Tests.Common`) |
| `PdfInsight.McpServer.Tests` | Инструменты stdio-сервера: `parse_pdf`, `inspect_region`, `diff_engines` | `PdfInsight.McpServer` |
| `PdfInsight.McpWeb.Tests` | HTTP-хост: старт DI-контейнера и эндпоинт `/mcp` (`initialize`, `tools/list`, `tools/call`) | `PdfInsight.McpWeb` |

`PdfInsight.Tests.Common` — обычная библиотека с общими хелперами
(`FakeLlamaServer`, `MinimalPdfBuilder`, `TestPipeline`, `PopplerLocator`); сама
тестов не содержит.

Проект `PdfInsight.Tests` по-прежнему намеренно **не** ссылается на серверные
проекты: запущенный MCP-сервер держит `PdfInsight.Core.dll` в своём `bin`, и если
тестовый проект тянул серверный, сборка падала с MSB3027 на копировании DLL.
Поэтому тесты серверов вынесены в отдельные проекты — так блокировка DLL не
мешает основной сборке. Не добавляйте ссылку серверного проекта обратно в
`PdfInsight.Tests`.

Если нужен однозначный вывод тестов, отключите русский язык CLI:

```powershell
$env:DOTNET_CLI_UI_LANGUAGE = "en"; dotnet test
```

В русскоязычном выводе числа идут как «не пройдено 0, пройдено 94», и наивный парсер
принимает «не пройдено 0» за «пройдено 0».
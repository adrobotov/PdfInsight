# PdfInsight

 [![M8ven Score]( https://m8ven.ai/badge/mcp/adrobotov/pdfinsight)](https://m8ven.ai/mcp/adrobotov/pdfinsight?s=readme )

MCP-сервер, который разбирает PDF и **сам сообщает, чему из своего текста не доверяет**.
Обычная обёртка над парсером отдаёт текст как факт; PdfInsight отдаёт текст вместе с
картой уверенности по блокам, чтобы агент точечно перепроверил проблемные места,
а не глотал 300 страниц целиком.

> 📚 **Подробная документация:** [docs/index.md](docs/index.md) —
> [архитектура](docs/architecture.md),
> [локальное развёртывание](docs/deployment-local.md),
> [сетевое/контейнерное развёртывание](docs/deployment-network.md),
> [конфигурация](docs/configuration.md),
> [использование сервисов](docs/using-services.md),
> [пакетные скрипты](scripts/README.md).

Четыре инструмента:

| Инструмент | Что делает | Нужен VLM |
|---|---|---|
| `parse_pdf` | Текстовый слой, классификация страниц, скоринг блоков, `low_confidence_blocks` | нет (`fast`); да (`hybrid`, `vlm`) |
| `inspect_region` | Рендерит область страницы и читает её через VLM | да |
| `diff_engines` | Сравнивает текстовый слой и VLM постранично, даёт `similarity` и `verdict` | да |
| `get_document_structure` | Закладки (outline), ссылки, аннотации и изображения документа | нет |

## Проекты решения

| Проект | Тип | Роль |
|---|---|---|
| `src/PdfInsight.Core` | библиотека | Ядро: парсинг (PdfPig), растеризация (poppler), скоринг блоков, сравнение текста, клиент к llama-server |
| `src/PdfInsight.McpServer` | exe (net10.0) | MCP-сервер по **stdio** (JSON-RPC) |
| `src/PdfInsight.McpWeb` | web (net10.0) | Тот же набор инструментов по **HTTP** (streamable MCP) — удалённый доступ |
| `tests/PdfInsight.Tests` | xunit | Тесты ядра (235) |
| `tests/PdfInsight.Tests.Common` | библиотека | Общие хелперы тестов (fake llama-server, генератор PDF, конструктор пайплайна) |
| `tests/PdfInsight.McpServer.Tests` | xunit | Тесты инструментов stdio-сервера (51) |
| `tests/PdfInsight.McpWeb.Tests` | xunit | Тесты HTTP-хоста: DI, эндпоинт `/mcp`, безопасность, `parse_pdf`, загрузка и лимиты (45) |
| `tests/PdfInsight.Extract.Tests` | xunit | Тесты CLI `extract-book` (18) |

Всего **349 тестов**. Сборка решения — `PdfInsight.slnx`.

## Быстрый старт

Собрать всё:

```powershell
dotnet build PdfInsight.slnx -c Debug
```

Проверить stdio-сервер без клиента — он говорит по JSON-RPC:

```powershell
npx @modelcontextprotocol/inspector dotnet run --project src/PdfInsight.McpServer
```

В Inspector: **Transport Type: STDIO** → **Connect** → вкладка **Tools** → `parse_pdf` →
`path` = абсолютный путь к PDF → **Run**.

В stdio-режиме доступ к файлам по умолчанию не ограничен
(`FileAccess:Enabled=false` в `src/PdfInsight.McpServer/appsettings.json`).
Ограничить можно через `PDFINSIGHT_FileAccess__Enabled=true` и
`PDFINSIGHT_FileAccess__AllowedDirectories__0=...`.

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
Она поднимает те же четыре инструмента (`parse_pdf`, `inspect_region`, `diff_engines`,
`get_document_structure`), но отдаёт их не через stdio, а по **HTTP-транспорту MCP** (streamable HTTP) на
эндпоинте `/mcp`. Логика не дублируется: проект ссылается на сборку
`PdfInsight.McpServer` и подключает её инструменты через
`WithToolsFromAssembly(typeof(PdfInsight.McpServer.Tools.ParsePdfTool).Assembly)`.

Чем отличается от stdio-сервера:

| | `PdfInsight.McpServer` (stdio) | `PdfInsight.McpWeb` (HTTP) |
|---|---|---|
| Транспорт | stdin/stdout (JSON-RPC) | HTTP `POST /mcp` |
| Запуск | `dotnet run --project .../McpServer` | `dotnet run --project .../McpWeb` |
| Порт | — (stdio) | `5198` (настраивается) |
| Доступ | локальный, один клиент | по сети, несколько клиентов |
| Сессия | постоянная (один клиент) | stateful streamable HTTP — сервер выдаёт `Mcp-Session-Id` |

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

### Безопасность и доступ к файлам (McpWeb)

Веб-версия слушает по HTTP и может быть доступна сети, поэтому у неё есть три
opt-in настройки безопасности (секция `Security` в `appsettings.json` или
`PDFINSIGHT_Security__*` в окружении; по умолчанию всё выключено):

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `Security:ApiKey` | `null` | Bearer-токен на `/mcp`. Пусто = аутентификация выключена. Задайте длинный случайный секрет для сетевого запуска; клиент шлёт `Authorization: Bearer <токен>` |
| `Security:AllowedCorsOrigins` | `[]` | Список Origin для браузерных MCP-клиентов (CORS). Пусто = CORS выключен (нативным клиентам он не нужен) |
| `Security:RequireHttps` | `false` | HTTPS-редирект (307). Включайте только когда TLS терминается (за прокси или с HTTPS-эндпоинтом) |

Эндпоинт `/health` не перекрывается bearer-токеном — его опрашивают healthcheck
и балансировщики. Bearer-проверка идёт до MCP-обработчика, сравнение токена —
constant-time (`CryptographicOperations.FixedTimeEquals`).

> **Доступ к файлам (важно, для веб-версии).** В `McpWeb` по умолчанию
> `FileAccess:Enabled=true` и пустой `AllowedDirectories`, что означает запрет
> чтения **всех** файлов (fail-safe).
> Для веб-версии обязательно задайте разрешённые директории
> (`PDFINSIGHT_FileAccess__AllowedDirectories__0=...` или в `appsettings.json`),
> иначе `parse_pdf`/`inspect_region`/`diff_engines` вернут `Access denied`.
> То же касается аргумента `url`: каталог скачивания (`Fetch:Directory`,
> по умолчанию `%TEMP%\pdfinsight-fetch`) нужно добавить в
> `FileAccess:AllowedDirectories`, иначе скачанный файл будет отклонён политикой.
> В `docker-compose.yml` это уже настроено: папка `docker/pdfs` монтируется в
> контейнер как `/data/pdfs` (read-only) и становится единственной разрешённой
> директорией; путь на хосте задаётся через `PDFINSIGHT_PDF_DIR`.

### Замечание по сборке (NETSDK1152)

`PdfInsight.McpWeb` ссылается на `PdfInsight.McpServer`, у которого свой
`appsettings.json` с `CopyToOutputDirectory=PreserveNewest`. При `publish` оба
файла попадают в выходную папку под одинаковым именем, и разрешение конфликтов
падает с `NETSDK1152`. В `PdfInsight.McpWeb.csproj` есть target
`_ExcludeServerAppSettings`, который гасит дублирующий файл до этого шага. Не
удаляйте его.

## Docker

Полный стек поднимается одной командой: `llama.cpp` с vision-моделью Qwen3-VL-4B
и HTTP-транспорт MCP (`PdfInsight.McpWeb`).

### Что поднимается

| Сервис | Образ | Порт на хосте | Назначение |
|---|---|---|---|
| `llama-cpp` | `ghcr.io/ggml-org/llama.cpp:server` | не публикуется (внутренний `8080`) | Qwen3-VL-4B: разбор сканов и низкоеуверенных блоков |
| `mcp-web` | собирается из `docker/Dockerfile.web` | `5198` | MCP по HTTP на `/mcp` |

Модель (~2.3 ГБ + 432 МБ mmproj) **не зашивается в образ** — монтируется томом
из папки на хосте, так что пересборка образа не тянет веса.

### Подготовка

1. Укажите путь к папке с моделью. Скопируйте пример и поправьте:

   ```powershell
   Copy-Item docker\.env.example docker\.env
   notepad docker\.env   # MODELS_DIR=D:\Models\Qwen3-VL-4B
   ```

   Ожидается, что в `MODELS_DIR` лежат `Qwen3VL-4B-Instruct-Q4_K_M.gguf` и
   `mmproj-Qwen3VL-4B-Instruct-Q8_0.gguf`.

2. Для GPU (RTX 5060 Ti) нужен установленный `nvidia-container-toolkit`.
   На CPU уберите блок `deploy.resources` в `docker-compose.yml` и поставьте
   `-ngl 0` в команде `llama-cpp`.
3. **Папка с PDF.** В `docker-compose.yml` разрешена только примонтированная
   директория: `docker/pdfs` на хосте (путь задаётся через `PDFINSIGHT_PDF_DIR`)
   монтируется в контейнер как `/data/pdfs` (read-only). Кладите разбираемые PDF
   туда и передавайте инструмента путь `/data/pdfs/<файл>.pdf` — иначе политика
   `FileAccess` вернёт `Access denied`.

### Запуск

```powershell
docker compose -f docker/docker-compose.yml up --build
```

Готово, когда `llama-cpp` проходит healthcheck (`docker compose -f docker/docker-compose.yml ps`, колонка health)
и `mcp-web` стартанул. MCP-эндпоинт: `http://localhost:5198/mcp`.

### Подключение клиента

```powershell
claude mcp add --transport http pdfinsight http://localhost:5198/mcp
```

### Остановка

```powershell
docker compose -f docker/docker-compose.yml down
```

> В `appsettings.json` зашит `Vlm:BaseUrl` для локальной разработки; в Docker
> адрес VLM переопределяется переменной `PDFINSIGHT_Vlm__BaseUrl` (на имя
> сервиса `llama-cpp` внутри compose-сети) — см. `docker-compose.yml`.

## Инструменты

### parse_pdf

```json
{ "path": "D:/docs/report.pdf", "mode": "fast", "pages": "5-20" }
```

Вместо `path` можно передать `url` — абсолютный http(s)-адрес PDF; файл
скачивается на сервере (лимиты и SSRF-защита в секции `Fetch`):

```json
{ "url": "https://example.com/report.pdf", "mode": "fast" }
```

- `mode`: `fast` (только текстовый слой), `hybrid` (добавляет починку через VLM) или `vlm` (каждая страница читается только моделью, без текстового слоя).
- `pages`: `5-20`, `1,3,7` или пусто = все страницы.
- `path` и `url` взаимно исключающие: нужен ровно один.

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
$env:PDFINSIGHT_Vlm__BaseUrl = "http://127.0.0.1:8080"
$env:PDFINSIGHT_Rendering__Dpi = "200"
```

Ключевые параметры:

- `Rendering:PopplerPath` — путь к `pdftoppm`. По умолчанию `pdftoppm` (ищется в
  `PATH`); если он не в `PATH` (например, лежит в MSYS2), укажите полный путь.
  В Docker-образе ставится системный `poppler-utils`.
- `Rendering:Dpi` — разрешение для VLM (150 по умолчанию). Таблицы читаются лучше на 200.
- `Scoring:LowConfidenceThreshold` — порог 0.75: ниже него блок попадает в
  `low_confidence_blocks`.
- `Routing:MinTextChars` — 30 непробельных символов; меньше = страница считается сканом.
- `Vlm:BaseUrl` — адрес llama-server.
- `Pipeline:MaxParallelVlm` — 2; на CPU больше не надо, inference упрётся в ядра.

## VLM (llama-server)

Для `fast`-режима VLM не нужен вообще. Для `hybrid`, `vlm`, `inspect_region` и `diff_engines`
нужен llama-server с vision-моделью. Есть два способа его поднять: **Docker**
(рекомендуется, см. раздел выше) или **нативно на Windows**.

### Нативно на Windows

| Компонент | Путь |
|---|---|
| llama-server | `D:\Tools\llama.cpp\build-cuda\bin\llama-server.exe` (CUDA-сборка, sm_120a) |
| Модель | `D:\Models\Qwen3-VL-4B\Qwen3VL-4B-Instruct-Q4_K_M.gguf` (2.3 GB) |
| Vision-проектор | `D:\Models\Qwen3-VL-4B\mmproj-Qwen3VL-4B-Instruct-Q8_0.gguf` (432 MB) |
| Скрипт запуска | `tools/start-vlm.bat` |
| Сборка CUDA | `tools/build-llama-cuda.bat` |

Модель скачана с [Qwen/Qwen3-VL-4B-Instruct-GGUF](https://huggingface.co/Qwen/Qwen3-VL-4B-Instruct-GGUF).

Запуск:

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

RTX 5060 Ti (Blackwell, sm_120a) требует свежей CUDA-сборки llama.cpp — её и
собирает `tools/build-llama-cuda.bat`. Старая сборка из MSYS2/OpenCL GPU не
видела и падала на CPU; CUDA-сборка её поддерживает, поэтому включён offload
(`-ngl 99`).

`--image-min-tokens 1024` добавлен из-за предупреждения самого llama.cpp: Qwen-VL
требует минимум 1024 image-token для корректной работы с привязкой к области
(grounding). Без него на точечных кропах возможны ошибки.

### Скорость

Замер на этой машине: полная страница 612×792 pt при 150 DPI — **~28 с** на запрос
(2104 prompt / 10 completion токенов). Для документа на 100 страниц в `hybrid`
закладывайте примерно час, поэтому точечный `inspect_region` почти всегда
выгоднее сплошного `hybrid`.

VLM-сервер не линкуется в процесс PdfInsight — только HTTP и `HttpClient`, поэтому
его можно держать отдельно и перезапускать независимо.

## Диагностика

Логи stdio-сервера идут в **stderr** (stdout занят под JSON-RPC — писать туда логи
нельзя). В Claude Code и Inspector они видны в панели сервера; в консоли:

```powershell
dotnet run --project src/PdfInsight.McpServer 2>&1 | Select-String -Pattern "warn|fail"
```

Ошибки инструментов приходят клиенту как `isError: true` с внятным текстом
(`File not found: ...`, `Invalid argument: Unknown mode 'turbo'...`,
`VLM unavailable: ...`) — не как безликое «An error occurred».

## Тесты и сборка

```powershell
dotnet test PdfInsight.slnx                # 349 тестов в четырёх проектах
dotnet build PdfInsight.slnx -c Release    # 0 предупреждений
```

Тесты разбиты на четыре проекта под `tests/`:

| Проект | Что покрывает | Ссылок |
|---|---|---|
| `PdfInsight.Tests` | Ядро: парсинг, скоринг, сравнение текста, кэш, пайплайн, `PdfRect`, Markdown, VLM-клиент | только `PdfInsight.Core` (через `Tests.Common`) |
| `PdfInsight.McpServer.Tests` | Инструменты stdio-сервера: `parse_pdf`, `inspect_region`, `diff_engines`, `get_document_structure` | `PdfInsight.McpServer` |
| `PdfInsight.McpWeb.Tests` | HTTP-хост: старт DI-контейнера и эндпоинт `/mcp`, безопасность, загрузка PDF, лимиты запросов | `PdfInsight.McpWeb` |
| `PdfInsight.Extract.Tests` | CLI `extract-book`: парсер аргументов, MCP-клиент, SSE, resume, интеграция с in-memory `McpWeb` | `extract-book`, `PdfInsight.McpWeb` |

`PdfInsight.Tests.Common` — обычная библиотека с общими хелперами
(`FakeLlamaServer`, `MinimalPdfBuilder`, `TestPipeline`, `PopplerLocator`); сама
тестов не содержит.

Проект `PdfInsight.Tests` намеренно **не** ссылается на серверные проекты:
запущенный MCP-сервер держит `PdfInsight.Core.dll` в своём `bin`, и если тестовый
проект тянул серверный, сборка падала с MSB3027 на копировании DLL. Поэтому тесты
серверов вынесены в отдельные проекты — так блокировка DLL не мешает основной
сборке. Не добавляйте ссылку серверного проекта обратно в `PdfInsight.Tests`.

Если нужен однозначный вывод тестов, отключите русский язык CLI:

```powershell
$env:DOTNET_CLI_UI_LANGUAGE = "en"; dotnet test
```

В русскоязычном выводе числа идут как «не пройдено 0, пройдено 94», и наивный парсер
принимает «не пройдено 0» за «пройдено 0».

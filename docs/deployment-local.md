# Развёртывание локально

Всё на одной машине, без контейнеров. Три части: VLM (llama-server), сам MCP-сервер
(stdio или HTTP) и клиент.

## Требования

- .NET SDK 10.0
- Poppler (`pdftoppm`) — для растеризации страниц перед отправкой в VLM.
  Нужен только для `hybrid`, `inspect_region`, `diff_engines`.
- llama-server с vision-моделью — для тех же трёх операций. В режиме `fast`
  VLM и Poppler не нужны вообще.

Проверка Poppler:

```powershell
pdftoppm -v
```

## 1. VLM (llama-server)

### Нативно на Windows (CUDA)

| Компонент | Путь |
|---|---|
| llama-server | `D:\Tools\llama.cpp\build-cuda\bin\llama-server.exe` |
| Модель | `D:\Models\Qwen3-VL-4B\Qwen3VL-4B-Instruct-Q4_K_M.gguf` (2.3 GB) |
| Vision-проектор | `D:\Models\Qwen3-VL-4B\mmproj-Qwen3VL-4B-Instruct-Q8_0.gguf` (432 MB) |

Собрать CUDA-сборку llama.cpp (один раз):

```powershell
tools/build-llama-cuda.bat
```

Запустить VLM:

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

> RTX 5060 Ti (Blackwell, sm_120a) требует свежей CUDA-сборки — её и собирает
> `build-llama-cuda.bat`. Старая сборка из MSYS2/OpenCL GPU не видела.
> `--image-min-tokens 1024` нужен Qwen-VL для корректного grounding.

### Про GPU

Если Vulkan/CUDA недоступны, уберите `-ngl 99` — модель посчитается на CPU
(i5-14400F), но заметно медленнее (~28 с на полную страницу при 150 DPI).

## 2. MCP-сервер

Есть два варианта транспорта. Выберите один.

### Вариант A: stdio (рекомендуется для одного локального клиента)

Сервер запускается как дочерний процесс клиента и общается через stdin/stdout.
Отдельный порт не нужен.

Проверить без клиента через официальный Inspector:

```powershell
npx @modelcontextprotocol/inspector dotnet run --project src/PdfInsight.McpServer
```

В Inspector: **Transport Type: STDIO** → **Connect** → **Tools** → `parse_pdf`.

По умолчанию stdio-сервер не ограничивает доступ к файлам
(`FileAccess:Enabled=false` в `src/PdfInsight.McpServer/appsettings.json`):
клиент запускает процесс локально и доверяется ему. Чтобы включить политику
доступа и для stdio, задайте:

```powershell
$env:PDFINSIGHT_FileAccess__Enabled = "true"
$env:PDFINSIGHT_FileAccess__AllowedDirectories__0 = "D:\Projects\AI\MCPserver01"
```

### Вариант B: HTTP (PdfInsight.McpWeb)

Поднимает тот же набор инструментов по HTTP на `/mcp`. Полезно, когда нужно
несколько клиентов или доступ с других машин.

```powershell
dotnet run --project src/PdfInsight.McpWeb -c Debug
```

По умолчанию слушает `http://localhost:5198`. Адрес задаётся в
`src/PdfInsight.McpWeb/Properties/launchSettings.json` или
через `ASPNETCORE_URLS`.

Логи HTTP-хоста идут в обычный stdout (в отличие от stdio-сервера, где stdout
занят под JSON-RPC).

> **Транспорт stateful.** `McpWeb` работает в stateful streamable-HTTP режиме:
> сервер выдаёт `Mcp-Session-Id` на `initialize`, а клиент несёт его в последующих
> запросах. Клиенты (Claude Code, Cursor, MCP Inspector) делают это автоматически.
>
> **Доступ к файлам (важно).** По умолчанию `FileAccess:Enabled=true` и пустой
> `AllowedDirectories` — это запрет чтения **всех** файлов (fail-safe). Для
> локального HTTP-варианта задайте разрешённую папку, иначе инструменты вернут
> `Access denied`:
>
> ```powershell
> $env:PDFINSIGHT_FileAccess__AllowedDirectories__0 = "D:\Projects\AI\MCPserver01"
> ```
>
> **Безопасность (опционально).** Bearer-токен на `/mcp`, CORS и HTTPS-редирект
> включаются секцией `Security` (`PDFINSIGHT_Security__*`); по умолчанию всё
> выключено. Для `Production`-окружения можно включить `Security:RequireApiKey=true`,
> чтобы сервер не стартовал без ключа. Health-эндпоинты `/health/live` (процесс жив)
> и `/health/ready` (VLM и Poppler) открыты без токена. Подробно — в
> [configuration.md](configuration.md).

## 3. Настройка путей

Скопируйте и поправьте `appsettings.json` нужного проекта, либо задайте
переменные окружения с префиксом `PDFINSIGHT_`:

```powershell
$env:PDFINSIGHT_Vlm__BaseUrl = "http://127.0.0.1:8080"
$env:PDFINSIGHT_Rendering__PopplerPath = "C:/msys64/ucrt64/bin/pdftoppm.exe"  # если pdftoppm не в PATH
```

Полный список параметров — в [configuration.md](configuration.md).

> В `args` клиентов пишите путь **прямыми слэшами** (`D:/Projects/...`) — в JSON
> двойной бэкслэш требует экранирования и легко ломает запрос.

## 4. Подключение клиента

Готовые сниппеты для VS Code, Claude Code и Cursor — в
[using-services.md](using-services.md#подключение-клиента).

## Проверка работоспособности

1. VLM отвечает: `curl http://127.0.0.1:8080/health` → `{"status":"ok"}`.
2. Сервер стартует без ошибок в stderr.
3. Вызов `parse_pdf` с `mode: "fast"` на любом PDF возвращает страницы и
   `summary` — VLM для этого не нужен.
4. Вызов `parse_pdf` с `mode: "hybrid"` на скане поднимает `pages_repaired`.

## Запуск тестов

```powershell
$env:DOTNET_CLI_UI_LANGUAGE = "en"; dotnet test PdfInsight.slnx
```

349 тестов (235 ядро + 51 stdio + 45 web + 18 extract-book). Тесты VLM-пути используют `FakeLlamaServer` (встроенный тест-дабл),
поэтому реальная модель для них не нужна. Тесты, требующие `pdftoppm`,
автоматически пропускаются, если Poppler не найден в `PATH`.

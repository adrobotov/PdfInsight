# Скрипты PdfInsight

Набор PowerShell-скриптов для пакетной обработки и разовых прогонов PdfInsight.
Все скрипты говорят со stdio-сервером `PdfInsight.McpServer` по JSON-RPC
(stdin/stdout) — так же, как обычный MCP-клиент.

## Предусловия

1. **Release-сборка** (скрипты запускают `PdfInsight.McpServer.dll` из `bin\Release`):

   ```powershell
   dotnet build PdfInsight.slnx -c Release
   ```

2. **VLM** — нужен для режимов `hybrid`/`vlm` (`parse_pdf`) и для `diff_engines`.
   Поднимите llama-server с vision-моделью (`tools\start-vlm.bat` или
   `docker compose -f docker/docker-compose.yml up -d`). Без VLM `fast`-режим и
   `get_document_structure` работают, остальные вернут `VLM unavailable`.

3. **Poppler** (`pdftoppm` в `PATH`) — нужен для растеризации страниц в
   `hybrid`/`vlm`/`diff_engines`. Для чистого `fast` не требуется.

> **Важно про примеры в `input\`.** Все тестовые PDF там — **растровые**
> (собраны из PNG, см. `tools\combine_to_pdf.py`), у них **нет текстового слоя**.
> Поэтому в режиме `fast` их страницы классифицируются как `scanned`, а markdown
> пустой — это корректное поведение. Чтобы реально прочитать такие файлы,
> используйте `hybrid` или `vlm` (они рендерят страницу и читают её моделью).

## Пакетный разбор примеров в `input\`

### `run-input-batch.ps1`

Прогоняет каждый PDF из `input\` через `parse_pdf` и пишет по одному markdown-файлу
на PDF плюс сводный отчёт. Запуск возобновляемый: PDF, у которого уже есть `.md`,
пропускается (если не задан `-Force`); кэш разбора на стороне сервера делает
повторные прогоны готовых файлов почти бесплатными.

```powershell
# Все примеры, быстрый режим (текстовый слой; для растровых примеров — пусто)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-input-batch.ps1

# Те же примеры, каждая страница читается только моделью (нужен VLM)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-input-batch.ps1 -Mode vlm

# Только один файл, перезаписать уже готовые результаты
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-input-batch.ps1 `
  -Filter 'test_math.pdf' -Force
```

Параметры:

| Параметр | По умолчанию | Назначение |
|---|---|---|
| `-InputDir` | `<repo>\input` | Каталог с PDF |
| `-OutputDir` | `<repo>\output\input-batch\<mode>` | Куда писать результаты |
| `-Mode` | `fast` | `fast` / `hybrid` / `vlm` |
| `-Filter` | `*.pdf` | Маска имён файлов |
| `-Force` | выкл | Пересоздать `.md`, даже если уже есть |
| `-TimeoutSeconds` | `1800` | Таймаут одного вызова `parse_pdf` |
| `-Dpi` | `0` (из конфига) | Разрешение растра для `hybrid`/`vlm` |

Результаты в `-OutputDir`: `<имя>.md` на каждый PDF, `report.md` (таблица),
`report.json` (машиночитаемо), `progress.log`, `server-stderr.log` (лог сервера).

### `run-input-diff.ps1`

Сравнивает текстовый слой и чтение VLM для каждого примера через `diff_engines`:
по страницам — `similarity` и `verdict` (agree/partial/disagree/...). Пишет
`<имя>.diff.md` с таблицей по страницам и сводный отчёт. Тоже возобновляемый.

```powershell
# Сравнить все примеры (нужен VLM)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-input-diff.ps1

# Один файл, свой DPI
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-input-diff.ps1 `
  -Filter 'test_tables.pdf' -Dpi 200 -Force
```

Параметры те же, что у `run-input-batch.ps1`, минус `-Mode` (diff всегда сравнивает
текстовый слой и VLM); `-OutputDir` по умолчанию — `<repo>\output\input-diff`.
Если VLM недоступен, скрипт не падает: в отчёте `vlm_available=false`, страницы уйдут
в `failed`.

### `McpStdio.ps1`

Общий модуль JSON-RPC/stdio (подключается через `. (Join-Path $PSScriptRoot 'McpStdio.ps1')`):
`New-McpSession` (старт сервера + `initialize`), `Invoke-McpTool`, `Close-McpSession`,
`Save-Utf8File`. Отдельный смысл не имеет — используется двумя скриптами выше.

> **Замечание про кодировку.** Файлы `.ps1` держите в **ASCII** (или UTF-8 **с BOM**).
> Windows PowerShell 5.1 читает скрипты без BOM в ANSI-кодировке, и многобайтные
> символы (например, длинное тире `—`) ломают разбор строк.

## Разовая оркестрация книги (525 страниц)

Скрипты ниже — ad-hoc оркестрация полного прогона конкретной книги
(`C:\Users\User\Downloads\linalgebra (1).pdf`, 525 страниц). Пути и число страниц
в них **зашиты**; для другого документа правьте `$pdf`/`$totalPages` в начале файла.

| Скрипт | Назначение |
|---|---|
| `run-hybrid-full.ps1` | Полный `hybrid`-разбор книги по 30 страниц за запрос, с дозапуском по кэшу; пишет объединённый markdown и лог. |
| `run-inspect-full.ps1` | Оркестратор: запускает N параллельных worker-процессов `inspect_region` по всей книге и сливает их части в `full-inspect.md`. |
| `run-inspect-worker.ps1` | Один worker `inspect_region`: рендерит свои страницы и просит VLM их расшифровать; пишет `part-<k>.md` (возобновляемый). |
| `run-inspect-split.ps1` | Второй проход для плотных страниц: режет область по свободному зазору между блоками и рекурсивно читает половины через `inspect_region`. |
| `run-inspect-chain.ps1` | Цепочка трёх фаз: ждать оркестратор → split-проход → слить все части. |
| `merge-inspect-parts.ps1` | Сливает все `part-*.md` в один markdown по номерам страниц, репортит отсутствующие. |

Типичный полный цикл книги:

```powershell
# 1. Параллельный постраничный inspect_region (2 worker'а под лимит KV-кэша)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-inspect-full.ps1
# 2. В другом окне — цепочка: split плотных страниц + слияние
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-inspect-chain.ps1
```

Результат — `%TEMP%\pdfinsight-inspect\full-inspect.md`.
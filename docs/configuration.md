# Конфигурация

Оба транспорта (`McpServer`, `McpWeb`) читают конфигурацию одинаково:

1. `appsettings.json` рядом с бинарником (копируется при сборке);
2. переменные окружения с префиксом `PDFINSIGHT_`.

Порядок: env-переменные **переопределяют** `appsettings.json` (добавляются
последними через `AddEnvironmentVariables("PDFINSIGHT_")`). Двойное нижнее
подчёркивание `__` соответствует вложенности секций.

```powershell
# appsettings.json:  "Vlm": { "BaseUrl": "..." }
$env:PDFINSIGHT_Vlm__BaseUrl = "http://127.0.0.1:8080"
```

## Полный пример appsettings.json

```json
{
  "Scoring": {
    "LowConfidenceThreshold": 0.75,
    "DigitRatioThreshold": 0.35,
    "SpecialCharRatioThreshold": 0.1,
    "FragmentedWordLength": 2.5
  },
  "Routing": { "MinTextChars": 30 },
  "Rendering": {
    "PopplerPath": "pdftoppm",
    "Dpi": 150,
    "TimeoutSeconds": 60,
    "TempDirectory": null
  },
  "Vlm": {
    "Enabled": true,
    "BaseUrl": "http://127.0.0.1:8080",
    "Model": "Qwen3-VL-4B-Instruct-UD-Q4_K_XL.gguf",
    "Temperature": 0.1,
    "MaxTokens": 2048,
    "TimeoutSeconds": 600
  },
  "Pipeline": {
    "MaxParallelVlm": 2,
    "SendScannedPagesToVlm": true
  },
  "Cache": { "Directory": null },
  "FileAccess": {
    "Enabled": true,
    "AllowedDirectories": []
  }
}
```

## Параметры

### Scoring — пороги скоринга блоков

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `LowConfidenceThreshold` | `0.75` | Ниже этого confidence блок попадает в `low_confidence_blocks` |
| `DigitRatioThreshold` | `0.35` | Доля цифр выше порога → флаг `digit_garbage` (кроме «похоже на число») |
| `SpecialCharRatioThreshold` | `0.1` | Доля необычных символов выше порога → флаг `special_chars` |
| `FragmentedWordLength` | `2.5` | Средняя длина слова ниже → флаг `fragmented` |

### Routing — классификация страниц

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `MinTextChars` | `30` | Меньше непробельных символов → страница считается `Scanned` |

### Rendering — растеризация (pdftoppm)

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `PopplerPath` | `pdftoppm` | Путь к `pdftoppm`. По умолчанию ищется в `PATH`; на Windows с MSYS2 может понадобиться полный путь |
| `Dpi` | `150` | Разрешение для VLM. Таблицы читаются лучше на 200 |
| `TimeoutSeconds` | `60` | Таймаут одного вызова pdftoppm |
| `TempDirectory` | `null` | Куда класть временные PNG; `null` = системный temp |

> **Важно для Docker:** в `appsettings.json` зашит Windows-путь к `pdftoppm`,
> которого нет в Linux-контейнере. `docker-compose.yml` переопределяет
> `PDFINSIGHT_Rendering__PopplerPath=pdftoppm` (системный из `poppler-utils`).
> Без этого VLM-путь (`hybrid`, `inspect_region`, `diff_engines`) падает с
> `Win32Exception` и тихо откатывается к текстовому слою.

### Vlm — клиент к llama-server

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `Enabled` | `true` | Выключатель: при `false` `hybrid` ведёт себя как `fast`, VLM не дёргается |
| `BaseUrl` | `http://127.0.0.1:8080` | Адрес llama-server |
| `Model` | `Qwen3-VL-4B-Instruct-UD-Q4_K_XL.gguf` | Имя модели в запросе (llama.cpp его игнорирует) |
| `Temperature` | `0.1` | Температура генерации |
| `MaxTokens` | `2048` | Максимум токенов в ответе |
| `TimeoutSeconds` | `600` | Таймаут запроса к VLM (CPU-inference полной страницы может идти минуты) |

### Pipeline — оркестрация

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `MaxParallelVlm` | `2` | Число одновременных VLM-запросов. На CPU больше не надо |
| `SendScannedPagesToVlm` | `true` | Отправлять ли `Scanned`-страницы целиком в VLM |

### Cache — кэш результатов

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `Directory` | `null` | Папка кэша; `null` = `%LOCALAPPDATA%\PdfInsight\cache` |

### FileAccess — политика доступа к файлам

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `Enabled` | `true` | Включить ограничение доступа к PDF-файлам. При `false` разрешены все пути (не рекомендуется для HTTP-транспорта) |
| `AllowedDirectories` | `[]` | Список разрешённых директорий. Путь должен находиться внутри одной из них. Пустой список при `Enabled=true` запрещает доступ ко всем файлам |

> **Важно для HTTP-транспорта:** политика доступа особенно критична для `McpWeb`,
> где клиент может передать произвольный путь. Для stdio-транспорта (`McpServer`)
> политика обычно не нужна, так как клиент доверяется локально.

## Переменные окружения

Любой ключ переопределяется переменной `PDFINSIGHT_<Секция>__<Ключ>`:

```powershell
$env:PDFINSIGHT_Vlm__BaseUrl        = "http://127.0.0.1:8080"
$env:PDFINSIGHT_Vlm__Enabled         = "false"
$env:PDFINSIGHT_Rendering__Dpi        = "200"
$env:PDFINSIGHT_Rendering__PopplerPath = "C:/msys64/ucrt64/bin/pdftoppm.exe"
$env:PDFINSIGHT_Scoring__LowConfidenceThreshold = "0.8"
$env:PDFINSIGHT_Pipeline__MaxParallelVlm = "4"
```

В Docker это задаётся в `environment:` сервиса `mcp-web`
(см. [deployment-network.md](deployment-network.md)).

## Где что применяется

| Проект | Файл конфигурации |
|---|---|
| `PdfInsight.McpServer` | `src/PdfInsight.McpServer/appsettings.json` |
| `PdfInsight.McpWeb` | `src/PdfInsight.McpWeb/appsettings.json` |
| `PdfInsight.McpWeb` (dev) | `.../appsettings.Development.json` (только уровни логирования) |

Оба файла по умолчанию идентичны. Меняйте оба, если значение должно действовать
для обоих транспортов, либо задавайте через env-переменные — они перекрывают всё.

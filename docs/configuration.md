# Конфигурация

Оба транспорта (`McpServer`, `McpWeb`) читают конфигурацию одинаково:

1. `appsettings.json` рядом с бинарником (копируется при сборке);
2. переменные окружения с префиксом `PDFINSIGHT_`.

Порядок: env-переменные **переопределяют** `appsettings.json` (добавляются
последними через `AddEnvironmentVariables("PDFINSIGHT_")`). Двойное нижнее
подчёркивание `__` соответствует вложенности секций; `__0`, `__1` — элементам
списков.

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
    "Model": "Qwen3VL-4B-Instruct-Q4_K_M.gguf",  // или "qwen4:latest" для Ollama
    "Temperature": 0.1,
    "MaxTokens": 2048,
    "TimeoutSeconds": 600,
    "HealthTimeoutSeconds": 5,
    "MaxAttempts": 3,
    "RetryDelayMs": 500,
    "RetryMaxDelayMs": 5000
  },
  "Pipeline": {
    "MaxParallelVlm": 2,
    "SendScannedPagesToVlm": true
  },
  "Cache": { "Directory": null },
  "Fetch": {
    "MaxSizeMb": 100,
    "TimeoutSeconds": 300,
    "AllowPrivateNetworks": false,
    "Directory": null
  },
  "FileAccess": {
    "Enabled": true,
    "AllowedDirectories": []
  },
  "Security": {
    "ApiKey": null,
    "RequireApiKey": false,
    "RequireHttps": false,
    "HttpsPort": 7107,
    "AllowedCorsOrigins": []
  },
  "Mcp": {
    "Stateless": false
  },
  "RateLimit": {
    "Enabled": false,
    "TokenLimit": 60,
    "TokensPerPeriod": 60,
    "ReplenishmentPeriodSeconds": 60
  }
}
```

> Секция `Security` действует **только у `McpWeb`** (HTTP-транспорт): bearer-токен,
> CORS и HTTPS-редирект имеют смысл лишь для сетевого доступа. У stdio-сервера
> (`McpServer`) она просто игнорируется.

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
| `Enabled` | `true` | Выключатель: при `false` `hybrid` ведёт себя как `fast`, режим `vlm` отклоняется, VLM не дёргается |
| `BaseUrl` | `http://127.0.0.1:8080` | Адрес llama-server |
| `Model` | `Qwen3VL-4B-Instruct-Q4_K_M.gguf` | Метка модели в запросе. llama.cpp его игнорирует: реально грузится файл из `MODELS_DIR` (см. `docker-compose.yml`). Значение приведено к тому же имени, что монтирует compose |
| `Temperature` | `0.1` | Температура генерации |
| `MaxTokens` | `2048` | Максимум токенов в ответе |
| `TimeoutSeconds` | `600` | Таймаут запроса к VLM (CPU-inference полной страницы может идти минуты) |
| `HealthTimeoutSeconds` | `5` | Таймаут проверки `/health` VLM (health-probe не должен висеть минутами) |
| `MaxAttempts` | `3` | Всего попыток при сбое соединения или 5xx. `1` отключает ретраи; 4xx, таймауты и отмена клиента не ретраятся |
| `RetryDelayMs` | `500` | Базовая пауза между попытками; растёт экспоненциально и ограничивается `RetryMaxDelayMs` |
| `RetryMaxDelayMs` | `5000` | Верхняя граница одной паузы. `Retry-After` больше этого значения игнорируется в пользу собственного backoff |

### Pipeline — оркестрация

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `MaxParallelVlm` | `2` | Число одновременных VLM-запросов. На CPU больше не надо |
| `SendScannedPagesToVlm` | `true` | Отправлять ли `Scanned`-страницы целиком в VLM |

### Cache — кэш результатов

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `Directory` | `null` | Папка кэша; `null` = `%LOCALAPPDATA%\PdfInsight\cache` |

### Fetch — скачивание PDF по URL

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `MaxSizeMb` | `100` | Максимальный размер скачиваемого файла |
| `MaxTotalMb` | `512` | Максимальный суммарный размер папки скачиваний; при превышении удаляются самые старые файлы. `0` = не ограничивать |
| `TimeoutSeconds` | `300` | Таймаут скачивания |
| `TtlHours` | `24` | Срок жизни скачанного файла для данного URL. Внутри срока повторный запрос того же URL не качает файл заново (и попадает в кэш парсинга). `0` = не переиспользовать |
| `AllowPrivateNetworks` | `false` | Разрешить loopback/приватные/links-local адреса. По умолчанию выключено (защита от SSRF) |
| `Directory` | `null` | Папка для скачанных файлов; `null` = подкаталог `%TEMP%\pdfinsight-fetch` |

Скачанный файл обрабатывается тем же пайплайном, что и локальный. Имя файла
выводится из URL (последний сегмент + короткий хеш), поэтому повторный вызов с тем
же URL переиспользует свежую копию. Если `FileAccess:Enabled=true`, каталог
`Directory` нужно добавить в `FileAccess:AllowedDirectories` — иначе политика
отклонит скачанный файл (в ответе инструмента будет подсказка с точным путём).

### FileAccess — политика доступа к файлам

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `Enabled` | `true` для `McpWeb`, `false` для `McpServer` | Включить ограничение доступа к PDF-файлам. При `false` разрешены все пути (не рекомендуется для HTTP-транспорта) |
| `AllowedDirectories` | `[]` | Список разрешённых директорий. Путь должен находиться внутри одной из них. **Пустой список при `Enabled=true` запрещает доступ ко всем файлам** |

> **Важно для HTTP-транспорта:** политика доступа особенно критична для `McpWeb`,
> где клиент может передать произвольный путь.
>
> **Из коробки веб-версия не читает ни одного файла** (`Enabled=true` + пустой
> список = fail-safe deny). Задайте `AllowedDirectories` — через env
> `PDFINSIGHT_FileAccess__AllowedDirectories__0=...` или в `appsettings.json`.
> В `docker-compose.yml` это уже настроено: `docker/pdfs` монтируется в контейнер
> как `/data/pdfs` и становится единственной разрешённой директорией.
>
> **Stdio-хост (`McpServer`) по умолчанию не ограничивает доступ к файлам**
> (`Enabled=false` в `src/PdfInsight.McpServer/appsettings.json`): клиент
> запускает процесс локально и доверяется ему. Чтобы ограничить и его, задайте
> `PDFINSIGHT_FileAccess__Enabled=true` и `AllowedDirectories`.
>
> Сопоставление префикса пути выполнено с учётом разделителя, поэтому `/allowed`
> не пропускает `/allowed-evil`.

### Security — транспортная безопасность (только McpWeb)

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `ApiKey` | `null` | Bearer-токен на `/mcp`. Пусто/`null` = аутентификация выключена. Задайте секрет для сетевого запуска; клиент шлёт `Authorization: Bearer <токен>` |
| `RequireApiKey` | `false` | При `true` запуск в окружении `Production` без `ApiKey` завершается ошибкой. Без `RequireApiKey` пустой ключ в `Production` допустим, но в лог пишется предупреждение |
| `AllowedCorsOrigins` | `[]` | Список Origin для браузерных MCP-клиентов (CORS). Пусто = CORS выключен. Можно несколько: `AllowedCorsOrigins__0`, `__1`, …; `*` разрешает любой origin |
| `RequireHttps` | `false` | HTTPS-редирект (307). Включайте только когда TLS терминается (за reverse-proxy или с HTTPS-эндпоинтом) |
| `HttpsPort` | `7107` | Порт, на который указывает HTTPS-редирект |

> Bearer-проверка выполняется middleware до MCP-обработчика; health-эндпоинты
> (`/health`, `/health/live`, `/health/ready`) не перекрываются — их дёргают
> healthcheck и балансировщики. Сравнение токена — за постоянное время
> (`CryptographicOperations.FixedTimeEquals`).
>
> **Health-эндпоинты `McpWeb`:** `/health/live` всегда отвечает `200`, пока жив
> процесс (его использует Docker `HEALTHCHECK`); `/health/ready` проверяет VLM и
> Poppler и возвращает `503`, если зависимость недоступна (его стоит опрашивать
> балансировщику). `/health` оставлен алиасом `/health/ready` для обратной
> совместимости. В `docker-compose.yml` для `mcp-web` уже настроен
> `Security:RequireApiKey=false` по умолчанию — включите его для сетевого
> развёртывания.

### Mcp — режим транспорта (только McpWeb)

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `Stateless` | `false` | Режим MCP-транспорта. `false` — stateful streamable HTTP: сервер выдаёт `Mcp-Session-Id` на `initialize` и требует его дальше (работают server→client уведомления, logging/progress). `true` — stateless: каждый запрос самодостаточен, сессии нет |

> **Stateful и балансировка:** в stateful-режиме все запросы одной сессии должны
> попадать на один и тот же инстанс (sticky sessions / session affinity) либо
> нужен общий стор сессий. Если это неудобно, включите `Stateless=true`: тогда
> балансировка обычная round-robin, но server→client уведомления недоступны.

### RateLimit — ограничение частоты запросов (только McpWeb)

| Ключ | По умолчанию | Что делает |
|---|---|---|
| `Enabled` | `false` | Включить rate limiting на `/mcp` |
| `TokenLimit` | `60` | Максимум токенов в ведре (ёмкость bucket) |
| `TokensPerPeriod` | `60` | Сколько токенов добавляется за период |
| `ReplenishmentPeriodSeconds` | `60` | Период пополнения, секунд |

> Ключ ведётся по bearer-токену (если есть) или по IP клиента. При превышении
> возвращается `429 Too Many Requests` с заголовком `Retry-After` (секунды).
> Эндпоинты `/health*` и `/metrics` не ограничиваются.

### Наблюдаемость (только McpWeb)

- `/metrics` — метрики в формате Prometheus (счётчики запросов, ошибок, длительность,
  распределение по кодам ответа). Отдаются без аутентификации.
- `X-Correlation-Id` — correlation id: если клиент не передал, генерируется;
  возвращается в заголовке ответа и попадает в аудит-лог каждого HTTP-запроса
  (кроме `/health*`).

## Переменные окружения

Любой ключ переопределяется переменной `PDFINSIGHT_<Секция>__<Ключ>`; элементы
списка — `PDFINSIGHT_<Секция>__<Список>__<индекс>`:

```powershell
$env:PDFINSIGHT_Vlm__BaseUrl        = "http://127.0.0.1:8080"
$env:PDFINSIGHT_Vlm__Enabled         = "false"
$env:PDFINSIGHT_Vlm__HealthTimeoutSeconds = "5"
$env:PDFINSIGHT_Rendering__Dpi        = "200"
$env:PDFINSIGHT_Rendering__PopplerPath = "C:/msys64/ucrt64/bin/pdftoppm.exe"
$env:PDFINSIGHT_Scoring__LowConfidenceThreshold = "0.8"
$env:PDFINSIGHT_Pipeline__MaxParallelVlm = "4"

# FileAccess (список разрешённых директорий)
$env:PDFINSIGHT_FileAccess__Enabled              = "true"
$env:PDFINSIGHT_FileAccess__AllowedDirectories__0 = "D:\Projects\pdfs"
$env:PDFINSIGHT_FileAccess__AllowedDirectories__1 = "\\nas\scans"

# Security (только McpWeb)
$env:PDFINSIGHT_Security__ApiKey                  = "длинный-случайный-секрет"
$env:PDFINSIGHT_Security__RequireApiKey           = "true"
$env:PDFINSIGHT_Security__AllowedCorsOrigins__0   = "https://app.example.com"
$env:PDFINSIGHT_Security__RequireHttps             = "false"
```

В Docker это задаётся в `environment:` сервиса `mcp-web` (см.
[deployment-network.md](deployment-network.md)) и в `docker/.env`.

## Где что применяется

| Проект | Файл конфигурации |
|---|---|
| `PdfInsight.McpServer` | `src/PdfInsight.McpServer/appsettings.json` |
| `PdfInsight.McpWeb` | `src/PdfInsight.McpWeb/appsettings.json` |
| `PdfInsight.McpWeb` (dev) | `.../appsettings.Development.json` (только уровни логирования) |

Секции `Scoring`/`Routing`/`Rendering`/`Vlm`/`Pipeline`/`Cache`/`FileAccess` в обоих
файлах по умолчанию идентичны. Секция `Security` есть только у `McpWeb`. Меняйте
общие секции в обоих файлах, либо задавайте через env-переменные — они перекрывают всё.

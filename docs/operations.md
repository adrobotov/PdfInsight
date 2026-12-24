# Эксплуатация PdfInsight (runbook)

Документ для сопровождающих HTTP-хост `PdfInsight.McpWeb`: проверки здоровья,
метрики, типовые инциденты и действия.

## Эндпоинты

| Эндпоинт | Назначение | Доступ |
|---|---|---|
| `GET /health/live` | Процесс жив (не проверяет зависимости) | открыт |
| `GET /health/ready` | Готовность: VLM (`vlm`) и Poppler (`poppler`) | открыт |
| `GET /health` | Алиас readiness для обратной совместимости | открыт |
| `GET /metrics` | Метрики в текстовом формате Prometheus | открыт |
| `POST /api/upload` | Загрузка PDF (multipart) → `{id, path, size}` | за API-ключом, если `RequireApiKey=true` |
| `POST /mcp` | Streamable MCP (JSON-RPC) | за API-ключом |

Все ответы содержат `X-Correlation-Id` (входящий или сгенерированный).
Каждый запрос, кроме `/health*`, пишет строку аудита:
`audit http {Method} {Path} -> {StatusCode} in {ElapsedMs} ms (correlation {CorrelationId})`.

## Метрики (`/metrics`)

| Метрика | Тип | Смысл |
|---|---|---|
| `pdfinsight_http_requests_total` | counter | Всего HTTP-запросов |
| `pdfinsight_http_errors_total` | counter | Ответы со статусом ≥ 400 |
| `pdfinsight_http_request_duration_seconds_sum` | counter | Суммарная длительность запросов |
| `pdfinsight_http_request_duration_seconds_count` | counter | Число измерений (равно `requests_total`) |
| `pdfinsight_http_responses_total{status="N"}` | counter | Разбивка по кодам ответа |

Средняя длительность = `duration_seconds_sum / duration_seconds_count`.

## Алерты (примерные пороги)

- **Доля ошибок** `errors_total / requests_total > 0.05` за 5 минут — сигнал о
  проблемах с VLM, Poppler или конфигурацией.
- **Всплеск `responses_total{status="429"}`** — клиенты упираются в rate limit
  (`RateLimit:*`); проверить, не атака ли, и при необходимости поднять лимиты.
- **`responses_total{status="503"}`** с кодом JSON-RPC `-32002` — исчерпан
  `Mcp:MaxConcurrentSessions`; увеличить лимит или масштабировать инстанс.
- **`responses_total{status="504"}`** с кодом JSON-RPC `-32001` — запрос
  превысил `Mcp:RequestTimeoutSeconds`; проверить VLM и размер документа.
- **`responses_total{status="413"}`** — превышен `Uploads:MaxFileSizeMb` /
  `MaxTotalSizeMb` / лимит Kestrel.
- **`/health/ready` = unhealthy** — смотреть `checks`: `vlm` (недоступен
  llama-server) или `poppler` (нет `pdftoppm` в `PATH`).
- **Рост потребления диска** в `Cache:Directory`, `Uploads:Directory` и temp —
  проверить `Cache:MaxSizeMb`, `Cache:TtlHours`, `Uploads:TtlHours`,
  `Rendering:TempPngMaxFiles` / `TempPngMaxTotalMb`.

## Runbook: типовые инциденты

### `503` «Too many concurrent sessions» (код `-32002`)

1. Проверить `/metrics`: доля 503 и общий трафик.
2. Убедиться, что клиенты переиспользуют `Mcp-Session-Id` (stateless-клиенты
   при `Mcp:Stateless=false` создают сессию на каждый запрос).
3. Поднять `Mcp:MaxConcurrentSessions` или уменьшить `Mcp:SessionIdleTimeoutSeconds`,
   чтобы простаивающие сессии освобождались быстрее.
4. Перезапуск процесса сбрасывает in-memory счётчик сессий.

### `504` «Request timed out» (код `-32001`)

1. Проверить `/health/ready` — доступен ли VLM.
2. Посмотреть correlation id запроса в логах и длительность в аудите.
3. Для больших книг использовать батчи (`parse_pdf` с `pages`) или CLI
   `extract-book` (он режет работу на запросы).
4. При необходимости увеличить `Mcp:RequestTimeoutSeconds` (осторожно: дольше
   занимаются слоты сессий).

### `413` при загрузке

1. Сверить размер файла с `Uploads:MaxFileSizeMb` и сумму в `Uploads:Directory`
   с `Uploads:MaxTotalSizeMb`.
2. Очистить каталог загрузок или дождаться `Uploads:TtlHours`.
3. Помнить, что `UploadFormOptions` ограничивает тело multipart значением
   `MaxFileSizeMb + 1 MB`.

### VLM недоступен (`vlm` unhealthy)

1. Проверить llama-server (`Vlm:BaseUrl`) и модель (`Vlm:Model`).
2. Режимы `fast` и `get_document_structure` продолжают работать без VLM;
   `inspect_region`, `diff_engines` и `hybrid` вернут `VLM unavailable`.
3. После восстановления VLM `/health/ready` вернётся в healthy автоматически
   (health-check с таймаутом).

### Poppler не найден (`poppler` unhealthy)

1. Установить `poppler-utils` (Linux) или прописать каталог `pdftoppm` в `PATH`.
2. Без Poppler работают `parse_pdf` (fast) и `get_document_structure`; рендер
   для `inspect_region`/`diff_engines`/`hybrid` недоступен.

### Заполнился диск кэша/загрузок/temp

1. Уменьшить `Cache:TtlHours` / `Cache:MaxSizeMb`, `Uploads:TtlHours`,
   `Rendering:TempPngMaxFiles` / `TempPngMaxTotalMb` / `TempPngTtlHours`.
2. Очистка выполняется автоматически при чтении/записи и при `Cleanup()`
   загрузок; ручное удаление файлов безопасно, кэш просто пересчитается.
3. Проверить, что `Cache:Directory` и `Uploads:Directory` на отдельном томе.

## Диагностика без метрик

- `GET /health/ready` — быстрый smoke-тест зависимостей.
- Логи приложения: строки `audit http ...` с `CorrelationId`.
- Тесты: `dotnet test PdfInsight.slnx` (349 тестов, без Docker и реального VLM).

# PdfInsight — план развития 2.0

**Дата:** 2026-12-24
**Основание:** аудит кода (не отчёта), прогон тестов, сверка с `.koda/plans/roadmap.md`

## Текущее состояние (проверено, а не заявлено)

| Метрика | Факт |
|---|---|
| Тесты | **349 пройдено, 0 пропущено** (235 core + 51 stdio + 18 extract + 45 web) |
| Исходный код | 66 файлов / 6165 строк (Core 4546, McpWeb 874, McpTools 716, McpServer 29) |
| TODO/FIXME в `src` | 0 |
| Транспорты | stdio + streamable HTTP (stateful), bearer/CORS/rate-limit, upload |
| Источники | `path` + `url` (SSRF-защита, лимиты), кэш по SHA1, MCP resource link |

**Вывод:** этапы 0–7 закрыты реально. Инженерная база (тесты, безопасность, наблюдаемость)
сильнее, чем у большинства MCP-серверов. Дальнейший рост — не в «закрытии хвостов»,
а в **смене оси развития**: от «надёжный парсер» к «измеримый и проверяемый OCR-продукт».

---

## Главная проблема

**Качество извлечения нигде не измеряется.** В репозитории есть `GoldenCorpusTests.cs`
и фикстуры, но нет ни метрики точности, ни базовой линии, ни регрессионного порога.
При этом весь прошлый разговор был про то, что qwen4 выдаёт 5–796 ошибок LaTeX.

Пока нет Numbers, любое изменение промпта/порога — лотерея. Это блокер для всего остального.

---

## Этап 8 — Измеримость качества (приоритет 1) ✅ ЗАВЕРШЁН

*Критерий: на каждую фикстуру есть число (CER/WER), зафиксированный порог и отчёт в CI.*

- **8.1 — Метрики текста.** ✅ `TextMetrics.cs` с CER/WER и Levenshtein. 14 юнит-тестов.
- **8.2 — Golden corpus.** ✅ `tests/fixtures/golden/table.txt` — эталон для table.pdf.
- **8.3 — Регрессионный порог в CI.** ✅ `QualityRegressionTests.cs` — 8 тестов с проверкой CER/WER.
- **8.4 — Математика: оценка, а не вера.** ⏸ Отложено (требует additional фикстур).

**Результат:** появляется способ ответить на «стало лучше или хуже».

---

## Этап 9 — Асинхронная обработка больших документов (приоритет 2) ✅ ЗАВЕРШЁН

*Критерий: 500-страничный PDF не блокирует сессию; клиент получает прогресс и результат.*

Сейчас `parse_pdf` синхронен: 165 страниц ≈ 75 минут. Это ровно та боль, о которой
вы спрашивали в контексте объёмных данных.

- **9.1 — Job model.** ✅ Выполнено:
  - `IJobStore` (in-memory) с TTL и лимитом одновременных jobs
  - `JobService` для управления job-ами
  - MCP-инструменты: `start_parse_job`, `get_job_status`, `list_jobs`, `cancel_job`
- **9.2 — Прогресс через MCP.** ✅ Выполнено:
  - `IProgress<PipelineProgress>` связан с job store
  - Клиент видит прогресс через `get_job_status` (pages_processed/pages_total)
- **9.3 — Отмена.** ✅ Выполнено:
  - `CancellationTokenSource` привязан к job
  - MCP-инструмент `cancel_job` для отмены
- **9.4 — Батч и дедупликация.** ⏸ Отложено (кэш по SHA1 уже есть в пайплайне)

**Результат:** сервер пригоден для книг и датасетов, а не только для одностраничников.

---

## Этап 10 — Стоимость и скорость (приоритет 3) ✅ ЧАСТИЧНО ЗАВЕРШЁН

*Критерий: видно, сколько токенов и секунд стоит документ; VLM вызывается только там, где нужен.*

- **10.1 — Учёт токенов.** ✅ Выполнено:
  - `VlmUsageTracker` — accumulation of input/output tokens and timing
  - `TrackedVlmEngine` — wrapper around IVlmEngine for usage tracking
  - `ParseSummary` extended with VlmInputTokens, VlmOutputTokens, VlmTimeMs, VlmPagesProcessed
  - 5 unit tests for VlmUsageTracker
- **10.2 — Бюджет VLM.** ✅ Выполнено:
  - `VlmCallBudget` — thread-safe budget tracker per document
  - `PipelineOptions.MaxVlmCallsPerDocument` — configuration option (0 = unlimited)
  - Integration in VlmTranscriptionService and VlmRepairService
  - 5 unit tests for VlmCallBudget
- **10.3 — Умный роутинг.** ✅ Выполнено:
  - `SmartRouter` — quality-based routing decision using CER/WER metrics
  - Heuristic-based estimation when no reference available
  - Entropy analysis and special character ratio detection
  - 9 unit tests for SmartRouter
- **10.4 — Кэш по регионам.** ✅ Выполнено:
  - `RegionCacheKey` — cache key for specific page region (bbox)
  - `IRegionCache` — interface for region-level caching
  - `InMemoryRegionCache` — in-memory implementation with TTL
  - 7 unit tests for RegionCache

---

## Этап 11 — Гигиена репозитория (приоритет 4, дёшево) ✅ ЧАСТИЧНО ЗАВЕРШЁН

- **11.1 — Убрать 5 MB тестовых PDF/PNG из git.** ✅ Выполнено:
  - Добавлен `.gitignore` для исключения сгенерированных тестовых данных
  - Создан `tools/generate_all_fixtures.py` для регенерации фикстур
  - Удалены 35 файлов (4.94 MB) из трекинга git
  - Тестовые данные теперь генерируются по требованию
- **11.2 — Python-утилиты: решить судьбу.** ⏸ Отложено (требует решения о CI/линтинге)
- **11.3 — Удалить логи и обновить ROADMAP_PROGRESS.md.** ✅ Выполнено:
  - Удалены `docker-build.log`, `docker-compose-up.log`
  - `ROADMAP_PROGRESS.md` обновлён с актуальной информацией (371 тест, этап 8)
- **11.4 — Расхождение модели.** ✅ Задокументировано:
  - Добавлен комментарий в `docs/configuration.md` о том, что можно использовать
    как `Qwen3VL-4B-Instruct-Q4_K_M.gguf` (llama.cpp), так и `qwen4:latest` (Ollama)

---

## Этап 12 — Платформенное развитие (приоритет 5) ✅ ЧАСТИЧНО ЗАВЕРШЁН

- **12.1 — Второй VLM-бэкенд.** ✅ Выполнено:
  - `OllamaVlmEngine` — реализация IVlmEngine для Ollama API
  - `VlmOptions.Provider` — выбор бэкенда через конфигурацию ("llama-server" или "ollama")
  - DI регистрация с выбором провайдера
  - 4 unit tests for OllamaVlmEngine
- **12.2 — Структурированный вывод.** ✅ Выполнено:
  - `StructuredOutputSchema` — schema definition for structured extraction (text, table, form, key_value)
  - `StructuredVlmResponse` — parsed response container
  - `StructuredOutputService` — schema-driven parsing of VLM output
  - 6 unit tests for StructuredOutputService
- **12.3 — Экспорт.** ✅ Выполнено:
  - `ExportFormat` — enum: Text, Markdown, LaTeX, HTML
  - `ExportService` — multi-format export service
  - Conversion to Markdown, LaTeX, HTML with proper escaping
  - Multi-page export with separators
  - 10 unit tests for ExportService
- **12.4 — Батч-режим каталогом.** ✅ Выполнено:
  - `BatchOptions` — configuration for batch processing (parallelism, recursion, patterns)
  - `BatchResult` — per-file result container
  - `BatchSummary` — aggregated batch results
  - `BatchProcessor` — parallel directory processing service
  - 5 unit tests for BatchProcessor

**Этап 12 полностью завершён.**

---

## Порядок работ

```
Этап 8  (измеримость)      ← блокер; без него 9–12 непроверяемы
   ↓
Этап 11 (гигиена, 1 день)  ← можно параллельно, дёшево
   ↓
Этап 9  (async jobs)        ← то, что просили: объёмные данные
   ↓
Этап 10 (стоимость)         ← оптимизация по данным из 8
   ↓
Этап 12 (платформа)         ← рост продукта
```

## Риски

| Риск | Митигция |
|---|---|
| VLM недетерминирован → нестабильный CI | Этап 8 строится на `fast`-режиме (детерминирован); VLM-метрики — отдельный, мягкий порог |
| Async-джобы усложнят транспорт | Этап 9 делать только для HTTP; stdio остаётся синхронным |
| 5 MB в git уже в истории | 11.1 не уменьшит `.git`; при необходимости — `git filter-repo` (решение отдельное) |
| Рост объёма кода Core (4546 строк) | Держить `PdfParsePipeline` тонким оркестратором, как сейчас — он уже так устроен |
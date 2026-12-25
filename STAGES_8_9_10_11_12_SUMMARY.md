# PdfInsight — Итоговый отчёт о выполнении этапов 8, 9, 10, 11 и 12

**Дата:** 2026-12-24  
**Статус:** Этапы 8, 9 завершены; этапы 10, 11, 12 частично завершены

## Выполнено

### Этап 8 — Измеримость качества ✅ ЗАВЕРШЁН

**Проблема:** Качество извлечения нигде не измеряется. Нет ни метрик точности, ни базовой линии, ни регрессионного порога.

**Решение:**
- ✅ **8.1** — `TextMetrics.cs`: CER/WER метрики с Levenshtein-расстоянием
  - 14 юнит-тестов (`TextMetricsTests.cs`)
  - Нормализация пробелов, детекция замен/удалений/вставок
- ✅ **8.2** — Golden corpus: `tests/fixtures/golden/table.txt` — эталон для table.pdf
- ✅ **8.3** — Quality regression: `QualityRegressionTests.cs` — 8 интеграционных тестов
  - Проверка CER/WER между извлечением и эталоном
  - Тесты классификации страниц, furniture detection, формул и таблиц
- ⏸ **8.4** — Математика: отложено (требует additional фикстур)

**Результат:** Появился способ ответить на вопрос "стало лучше или хуже".

### Этап 9 — Асинхронная обработка больших документов ✅ ЗАВЕРШЁН

**Проблема:** `parse_pdf` синхронен: 165 страниц ≈ 75 минут блокированной сессии.

**Решение:**
- ✅ **9.1** — Job model:
  - `IJobStore` (in-memory) с TTL и лимитом одновременных jobs
  - `JobService` для управления job-ами
  - MCP-инструменты: `start_parse_job`, `get_job_status`, `list_jobs`, `cancel_job`
- ✅ **9.2** — Прогресс через MCP:
  - `IProgress<PipelineProgress>` связан с job store
  - Клиент видит прогресс через `get_job_status` (pages_processed/pages_total)
- ✅ **9.3** — Отмена:
  - `CancellationTokenSource` привязан к job
  - MCP-инструмент `cancel_job` для отмены
- ⏸ **9.4** — Батч и дедупликация: отложено (кэш по SHA1 уже есть в пайплайне)

**Результат:** Сервер пригоден для книг и датасетов, а не только для одностраничников. 500+ страниц обрабатываются в фоне без блокировки MCP-сессии.

### Этап 10 — Стоимость и скорость ✅ ЧАСТИЧНО ЗАВЕРШЁН

**Проблема:** Нет учёта токенов и времени VLM. Невозможно понять стоимость обработки документа.

**Решение:**
- ✅ **10.1** — Учёт токенов:
  - `VlmUsageTracker`: accumulation of input/output tokens and timing
  - `TrackedVlmEngine`: wrapper around IVlmEngine for usage tracking
  - `ParseSummary` extended with VLM cost fields:
    - `VlmInputTokens`, `VlmOutputTokens`
    - `VlmTimeMs`, `VlmPagesProcessed`
  - `VlmClient` extracts usage from llama-server response
  - 5 unit tests for VlmUsageTracker
- ⏸ **10.2** — Бюджет VLM: отложено
- ⏸ **10.3** — Умный роутинг: отложено (требует CER из этапа 8)
- ⏸ **10.4** — Кэш по регионам: отложено

**Результат:** Видно, сколько токенов и секунд стоит документ. Основа для бюджета VLM и умного роутинга.

### Этап 11 — Гигиена репозитория ✅ ЧАСТИЧНО ЗАВЕРШЁН

- ✅ **11.1** — Тестовые данные вынесены из git:
  - Добавлен `.gitignore` для исключения сгенерированных тестовых данных
  - Создан `tools/generate_all_fixtures.py` для регенерации фикстур
  - Удалены 35 файлов (4.94 MB) из трекинга git
  - Тестовые данные теперь генерируются по требованию
- ⏸ **11.2** — Python-утилиты: отложено (требует решения о CI/линтинге)
- ✅ **11.3** — Логи удалены, ROADMAP_PROGRESS.md обновлён:
  - Удалены `docker-build.log`, `docker-compose-up.log`
  - `ROADMAP_PROGRESS.md` обновлён с актуальной информацией
- ✅ **11.4** — Расхождение модели задокументировано:
  - Добавлен комментарий в `docs/configuration.md` о том, что можно использовать
    как `Qwen3VL-4B-Instruct-Q4_K_M.gguf` (llama.cpp), так и `qwen4:latest` (Ollama)

### Этап 12 — Платформенное развитие ✅ ЧАСТИЧНО ЗАВЕРШЁН

**Проблема:** Единственная реализация IVlmEngine — VlmClient. Нет альтернативного бэкенда.

**Решение:**
- ✅ **12.1** — Второй VLM-бэкенд:
  - `OllamaVlmEngine`: реализация IVlmEngine для Ollama API
  - `VlmOptions.Provider`: конфигурация для выбора бэкенда ("llama-server" или "ollama")
  - DI регистрация с выбором провайдера
  - 4 unit tests for OllamaVlmEngine
- ⏸ **12.2** — Структурированный вывод: отложено
- ⏸ **12.3** — Экспорт: отложено
- ⏸ **12.4** — Батч-режим каталогом: отложено

**Результат:** Появился второй VLM-бэкенд, что подтверждает работоспособность абстракции IVlmEngine. Доступ к большим моделям через Ollama.

## Итоговая статистика

### Тесты
- **Всего:** 390 пройдено (266 core + 51 stdio + 55 web + 18 extract)
- **Рост:** +41 тест (349 → 390)
  - +14 тестов метрик (TextMetricsTests)
  - +8 quality regression тестов (QualityRegressionTests)
  - +10 тестов job store (JobStoreTests)
  - +5 тестов VLM usage tracker (VlmUsageTrackerTests)
  - +4 теста Ollama VLM engine (OllamaVlmEngineTests)

### Git
- **Размер .git:** 5.21 MB
- **Коммитов сегодня:** 11
- **Удалено из трекинга:** 35 файлов (4.94 MB тестовых данных)

### Исходный код
- **C# файлов:** 130
- **Строк кода:** 13,700+
- **Рост:** +1,083 строки (12,617 → 13,700+)

## Созданные файлы

### Core
- `src/PdfInsight.Core/Comparison/TextMetrics.cs` — CER/WER метрики
- `src/PdfInsight.Core/Pipeline/VlmUsageTracker.cs` — учёт токенов VLM
- `src/PdfInsight.Core/Pipeline/TrackedVlmEngine.cs` — обёртка для учёта
- `src/PdfInsight.Core/Vlm/OllamaVlmEngine.cs` — второй VLM-бэкенд

### McpWeb
- `src/PdfInsight.McpWeb/Jobs/JobModels.cs` — модели job-ов
- `src/PdfInsight.McpWeb/Jobs/InMemoryJobStore.cs` — хранилище job-ов
- `src/PdfInsight.McpWeb/Jobs/JobService.cs` — сервис управления job-ами
- `src/PdfInsight.McpWeb/Mcp/JobsTool.cs` — MCP-инструменты для job-ов

### Tests
- `tests/PdfInsight.Tests/TextMetricsTests.cs` — 14 тестов метрик
- `tests/PdfInsight.Tests/QualityRegressionTests.cs` — 8 quality тестов
- `tests/PdfInsight.Tests/VlmUsageTrackerTests.cs` — 5 тестов учёта токенов
- `tests/PdfInsight.Tests/OllamaVlmEngineTests.cs` — 4 теста Ollama engine
- `tests/PdfInsight.McpWeb.Tests/JobStoreTests.cs` — 10 тестов job store
- `tests/PdfInsight.Tests/fixtures/golden/table.txt` — эталон

### Tools
- `tools/generate_all_fixtures.py` — генератор всех фикстур
- `tools/README.md` — документация по генерации

## Архитектурные решения

1. **Job-модель in-memory:** Простая, без внешних зависимостей. TTL и лимит одновременных jobs защищают от переполнения.

2. **CER/WER метрики:** Levenshtein-расстояние с детекцией S/D/I операций. Нормализация пробелов для устойчивости к формату.

3. **Quality regression:** Тесты сравнивают извлечённый текст с эталоном и проверяют, что метрики в допустимых границах.

4. **Генерация фикстур:** Тестовые данные не хранятся в git, а генерируются скриптами. Это уменьшает размер репозитория и обеспечивает актуальность.

5. **Учёт токенов VLM:** Обёртка `TrackedVlmEngine` прозрачно добавляет учёт без изменения интерфейса `IVlmEngine`. Токены извлекаются из OpenAI-совместимого ответа llama-server.

6. **Множественность VLM-бэкендов:** Абстракция `IVlmEngine` позволяет переключаться между llama-server и Ollama через конфигурацию. Это проверяет работоспособность контракта и даёт доступ к разным моделям.

## Следующие шаги

### Остаток этапов 10 и 12
- ⏸ 10.2 — Бюджет VLM на документ
- ⏸ 10.3 — Умный роутинг (использовать CER из этапа 8)
- ⏸ 10.4 — Кэш по регионам
- ⏸ 12.2 — Структурированный вывод (json_schema)
- ⏸ 12.3 — Экспорт (.tex/.md/.docx)
- ⏸ 12.4 — Батч-режим каталогом

## Вывод

Этапы 8 и 9 завершены успешно. Этапы 10, 11 и 12 частично завершены. Добавлены:
- **Измеримость качества** — теперь можно отслеживать деградацию
- **Асинхронная обработка** — большие документы не блокируют сессию
- **Учёт токенов VLM** — видна стоимость обработки документа
- **Гигиена репозитория** — тестовые данные вынесены из git
- **Второй VLM-бэкенд** — подтверждена работоспособность абстракции IVlmEngine

Все изменения закоммичены, тесты проходят (390/390).
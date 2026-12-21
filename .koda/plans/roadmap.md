# PdfInsight — план развития

План составлен по итогам аудита решения (ядро, транспорты, тесты, инфраструктура).
Подтверждённые решения:

- политика доступа к файлам регулируется **для обоих сценариев** (stdio и HTTP);
- нужен **релизный артефакт** (образ в registry + артефакты сборки);
- **приоритет — эксплуатация** (этап эксплуатации поднят выше продуктового).

Порядок этапов: 0 (ядро) → 1 (безопасность) → 2 (тесты/CI) → 3 (эксплуатация, приоритет) → 4 (продукт).

> **Пересмотр от 2026-12-21.** Этапы 0–4 закрыты коммитами, но повторный аудит кода
> показал, что часть задач сделана формально или не доделана (см. «Фактический статус»
> в конце файла). Реальная работа вынесена в этапы 5–7. Приоритет по-прежнему —
> эксплуатация и безопасность.

---

## Этап 0 — Стабилизация ядра (корректность данных)

*Критерий: ни один сценарий не портит текст молча, кэш не ломает и не забивает диск, отмена работает, сводка правдива.*

- [x] **Задача 0.1 — Заменить безусловную `FixMojibake` на детекцию кодировки и исправить карту** (S)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Parsing/MojibakeRepairer.cs (новый)
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - tests/PdfInsight.Tests/MojibakeRepairerTests.cs (новый)
        - tests/PdfInsight.Tests/PdfParsePipelineTests.cs

- [x] **Задача 0.2 — Сделать кэш и временные файлы надёжными и ограниченными** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Cache/ParseCache.cs
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - src/PdfInsight.McpServer/appsettings.json
        - src/PdfInsight.McpWeb/appsettings.json
        - tests/PdfInsight.Tests/FileParseCacheTests.cs
        - tests/PdfInsight.Tests/PdfParsePipelineTests.cs

- [x] **Задача 0.3 — Починить контракт отмены и таймаутов** (S)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Rendering/PdfRenderer.cs
        - src/PdfInsight.Core/Vlm/VlmClient.cs
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - src/PdfInsight.McpServer/Program.cs
        - src/PdfInsight.McpWeb/Program.cs
        - tests/PdfInsight.Tests/VlmClientTests.cs
        - tests/PdfInsight.Tests/PdfRendererTests.cs

- [ ] **Задача 0.4 — Повысить устойчивость VLM-клиента** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Vlm/VlmClient.cs
        - src/PdfInsight.Core/Vlm/VlmOptions.cs
        - src/PdfInsight.McpServer/appsettings.json
        - tests/PdfInsight.Tests/VlmClientTests.cs
        - tests/PdfInsight.Tests/VlmPipelineTests.cs

- [ ] **Задача 0.5 — Откалибровать скоринг и вес уверенности страницы** (S)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - src/PdfInsight.Core/Scoring/ConfidenceScorer.cs
        - src/PdfInsight.Core/Parsing/BlockBuilder.cs
        - tests/PdfInsight.Tests/ConfidenceScorerTests.cs
        - tests/PdfInsight.Tests/PdfParsePipelineTests.cs

- [ ] **Задача 0.6 — Привести модели и сводку в соответствие с реальностью** (S)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Models/PdfModels.cs
        - src/PdfInsight.Core/Parsing/PdfTextExtractor.cs
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - tests/PdfInsight.Tests/PdfParsePipelineTests.cs

---

## Этап 1 — Безопасность и границы ресурсов

*Критерий: HTTP-сервер нельзя использовать для чтения произвольных файлов или укладки CPU/RAM; лимиты едины для всех подключений.*

- [ ] **Задача 1.1 — Ввести политику доступа к файлам** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Security/FileAccessPolicy.cs (новый)
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - src/PdfInsight.McpServer/Tools/ParsePdfTool.cs
        - src/PdfInsight.McpServer/Tools/InspectRegionTool.cs
        - src/PdfInsight.McpServer/Tools/DiffEnginesTool.cs
        - src/PdfInsight.McpServer/ToolResult.cs
        - docs/configuration.md

- [ ] **Задача 1.2 — Ограничить аргументы и объём запроса** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Parsing/PageRangeParser.cs
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - src/PdfInsight.Core/Rendering/PdfRenderer.cs
        - src/PdfInsight.McpWeb/Program.cs
        - tests/PdfInsight.Tests/PageRangeParserTests.cs
        - tests/PdfInsight.McpServer.Tests/McpToolTests.cs

- [ ] **Задача 1.3 — Единый глобальный лимитер VLM и ограниченный параллельный ремонт регионов** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Vlm/VlmConcurrencyLimiter.cs (новый)
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - src/PdfInsight.McpServer/Program.cs
        - src/PdfInsight.McpWeb/Program.cs
        - tests/PdfInsight.Tests/VlmPipelineTests.cs

- [ ] **Задача 1.4 — Закрыть HTTP-транспорт** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.McpWeb/Program.cs
        - src/PdfInsight.McpWeb/appsettings.json
        - docker/docker-compose.yml
        - docker/.env.example
        - docs/deployment-network.md

---

## Этап 2 — Честные тесты и CI

*Критерий: зелёный CI означает реально выполненный рендер/VLM/транспорт; регрессии ловятся на Windows и Linux.*

- [ ] **Задача 2.1 — Убрать тихие пропуски в тестах** (S)
    - Навыки: writing-tests, koda-coder
    - Файлы:
        - tests/PdfInsight.Tests.Common/Support/PopplerLocator.cs
        - tests/PdfInsight.Tests/PdfRendererTests.cs
        - tests/PdfInsight.Tests/VlmPipelineTests.cs
        - tests/PdfInsight.McpServer.Tests/McpToolTests.cs
        - .github/workflows/ci.yml

- [ ] **Задача 2.2 — Расширить фикстуры и покрытие ядра** (M)
    - Навыки: writing-tests
    - Файлы:
        - tests/PdfInsight.Tests.Common/Support/MinimalPdfBuilder.cs
        - tests/PdfInsight.Tests/PdfParsePipelineTests.cs
        - tests/PdfInsight.Tests/FileParseCacheTests.cs
        - tests/PdfInsight.Tests/VlmPipelineTests.cs
        - tests/PdfInsight.Tests/PageRouterTests.cs

- [ ] **Задача 2.3 — Добавить e2e-тесты транспортов** (M)
    - Навыки: writing-tests, koda-coder
    - Файлы:
        - tests/PdfInsight.McpServer.Tests/StdioProtocolTests.cs (новый)
        - tests/PdfInsight.McpWeb.Tests/McpEndpointTests.cs
        - tests/PdfInsight.Tests.Common/Support/FakeLlamaServer.cs

- [ ] **Задача 2.4 — Усилить CI** (S)
    - Навыки: github-cli, koda-coder
    - Файлы:
        - .github/workflows/ci.yml
        - PdfInsight.slnx

---

## Этап 3 — Эксплуатационная зрелость и релиз (приоритет)

*Критерий: сборка воспроизводима, конфигурация одна и валидируется на старте, есть наблюдаемость, health и релизный артефакт.*

- [ ] **Задача 3.1 — Убрать дублирование DI/конфигурации и валидировать опции** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.McpServer/Hosting/PdfInsightServiceCollectionExtensions.cs (новый)
        - src/PdfInsight.McpServer/Program.cs
        - src/PdfInsight.McpWeb/Program.cs
        - src/PdfInsight.McpWeb/PdfInsight.McpWeb.csproj
        - src/PdfInsight.McpServer/PdfInsight.McpServer.csproj
        - src/PdfInsight.McpServer/appsettings.json
        - src/PdfInsight.McpWeb/appsettings.json

- [ ] **Задача 3.2 — Добавить наблюдаемость, health и graceful shutdown** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.McpWeb/Program.cs
        - src/PdfInsight.McpWeb/appsettings.json
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - src/PdfInsight.Core/Vlm/VlmClient.cs
        - docker/Dockerfile.web
        - docker/docker-compose.yml

- [ ] **Задача 3.3 — Укрепить контейнеры и воспроизводимость** (M)
    - Навыки: koda-coder
    - Файлы:
        - docker/Dockerfile.web
        - docker/docker-compose.yml
        - docker/.dockerignore
        - docs/deployment-network.md

- [ ] **Задача 3.4 — Версионирование, релиз и гигиена репозитория** (M)
    - Навыки: github-cli, koda-coder
    - Файлы:
        - Directory.Build.props (новый)
        - .github/workflows/ci.yml
        - .github/workflows/release.yml (новый)
        - PdfInsight.slnx
        - .vscode/mcp.json
        - tools/extract-book/Program.cs
        - tools/extract-book.ps1
        - README.md
        - docs/configuration.md
        - docs/deployment-local.md

---

## Этап 4 — Развитие продукта (дифференциатор — карта доверия)

*Критерий: агент получает больше полезных сигналов о структуре и проблемных местах без роста числа «слепых зон».*

- [ ] **Задача 4.1 — Отдавать метаданные и структуру документа** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Parsing/PdfTextExtractor.cs
        - src/PdfInsight.Core/Models/PdfModels.cs
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - src/PdfInsight.McpServer/Tools/ParsePdfTool.cs
        - docs/using-services.md

- [ ] **Задача 4.2 — Детекция таблиц** (L)
    - Навыки: research, koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Parsing/BlockBuilder.cs
        - src/PdfInsight.Core/Models/PageKind.cs
        - src/PdfInsight.Core/Scoring/ConfidenceScorer.cs
        - src/PdfInsight.Core/Parsing/MarkdownRenderer.cs
        - tests/PdfInsight.Tests/BlockBuilderTests.cs
        - tests/PdfInsight.Tests/ConfidenceScorerTests.cs
        - tests/PdfInsight.Tests/MarkdownRendererTests.cs

- [ ] **Задача 4.3 — Улучшить классификацию и многоязычность** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Routing/PageRouter.cs
        - src/PdfInsight.Core/Scoring/ConfidenceScorer.cs
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - tests/PdfInsight.Tests/PageRouterTests.cs
        - tests/PdfInsight.Tests/ConfidenceScorerTests.cs

---

## Фактический статус этапов 0–4 (пересмотр от 2026-12-21)

Повторный аудит кода (а не отчёта `ROADMAP_PROGRESS.md`) дал такую картину:

| Задача | Заявлено | Фактически |
|---|---|---|
| 0.1 MojibakeRepairer | сделано | **сделано** (12 тестов) |
| 0.2 кэш/временные файлы | сделано | **сделано** (TTL, лимит, битый кэш, diff-кэш) |
| 0.3 отмена/таймауты | сделано | **сделано** (VlmClient владеет таймаутом, отмена не маскируется) |
| 0.4 устойчивость VLM | сделано | **частично**: ретраи и лимит ответа есть, но тест ретраев — пустая заглушка |
| 0.5 скоринг | сделано | **сделано** (`ComputePageConfidence` с весами) |
| 0.6 модели/сводка | сделано | **частично**: `DocumentInfo` есть, но `Language` всегда `null` |
| 1.1 политика доступа | сделано | **не закрыто**: `StartsWith` допускает обход (`/allowed-evil`), по умолчанию выключена, нет секции в `appsettings.json` и в `docs/configuration.md`, `InspectRegionAsync` не проверяет `Vlm:Enabled` |
| 1.2 лимиты аргументов | сделано | **сделано** (`PageRangeParser` ≤ 1000 страниц) |
| 1.3 глобальный лимитер VLM | сделано | **не закрыто**: `VlmConcurrencyLimiter` создаётся локально на каждый вызов, не зарегистрирован в DI, в `InspectRegionAsync` лимита нет вовсе |
| 1.4 закрытие HTTP | сделано | **частично**: лимиты Kestrel есть, но нет аутентификации и graceful shutdown |
| 2.1 тихие пропуски | сделано | **не закрыто**: в тестах остались мёртвые `if (poppler is null) return;`, а `PopplerLocator.Find()` теперь бросает — на машинах без Poppler тесты падают вместо пропуска |
| 2.2 фикстуры | сделано | **сделано** (многостраничные PDF) |
| 2.3 e2e транспортов | сделано | **частично**: `Tool_call_returns_a_json_payload` проверяет только статус-код |
| 2.4 CI | сделано | **сделано** (Windows + Linux + docker smoke) |
| 3.1 DI/конфиг | сделано | **сделано** (`AddPdfInsightCore`), но нет валидации опций на старте |
| 3.2 наблюдаемость/health | сделано | **частично**: `/health` без проверок (всегда Healthy), нет JSON-логов |
| 3.3 контейнеры | сделано | **частично**: нет non-root, healthcheck, лимитов ресурсов; compose публикует порт llama 8081 наружу |
| 3.4 версионирование/релиз | сделано | **частично**: есть GHCR-образ, но нет артефактов сборки (zip), `actions/create-release@v1` устарел |
| 4.1 метаданные | сделано | **сделано** (`DocumentInfo` в `ParseResult`) |
| 4.2 детекция таблиц | отложено | **заготовка**: `TableDetector` подключён, но `MarkdownRenderer` рендерит таблицы «как есть», тестов нет |
| 4.3 классификация/язык | отложено | **не сделано**: `PageRouter.DetectScript` — мёртвый код, нигде не вызывается |

Дополнительно: кэш не содержит версии схемы/настроек, поэтому после изменения логики
парсинга или порогов скоринга старые записи возвращают устаревший результат.

---

## Этап 5 — Безопасность и надёжность (хвосты этапа 1, приоритет)

*Критерий: политика доступа реально блокирует обход и включена по умолчанию; лимит VLM один на процесс; кэш не выдаёт протухшие результаты.*

- [x] **Задача 5.1 — Починить политику доступа к файлам** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Security/FileAccessPolicy.cs
        - src/PdfInsight.McpServer/ToolResult.cs
        - src/PdfInsight.McpServer/appsettings.json
        - src/PdfInsight.McpWeb/appsettings.json
        - docs/configuration.md
        - tests/PdfInsight.Tests/FileAccessPolicyTests.cs (новый)
    - Что сделать:
        - заменить `StartsWith` на сравнение с учётом разделителя путей (иначе `/allowed` пропускает `/allowed-evil`);
        - разрешить symlink/reparse-point осознанно (или документально запретить);
        - включить `FileAccess:Enabled=true` по умолчанию для HTTP-транспорта и добавить секцию `FileAccess` в `appsettings.json` и `docs/configuration.md`;
        - `UnauthorizedAccessException` → читаемая ошибка инструмента (`ToolResult.Describe`);
        - в `InspectRegionAsync` уважать `Vlm:Enabled` (не дёргать VLM при выключенном).
        - тесты: обход через соседний каталог с общим префиксом, вне списка, точное совпадение каталога, выключенная политика.

- [x] **Задача 5.2 — Сделать лимитер VLM глобальным** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Vlm/VlmConcurrencyLimiter.cs
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - src/PdfInsight.McpServer/Hosting/ServiceCollectionExtensions.cs
        - tests/PdfInsight.Tests/VlmPipelineTests.cs
    - Что сделать: зарегистрировать `VlmConcurrencyLimiter` как singleton в DI; использовать его в `ParseAsync`, `InspectRegionAsync` и `DiffEnginesAsync` вместо локальных `SemaphoreSlim`; тест, что параллельные вызовы не превышают `Pipeline:MaxParallelVlm`.

- [x] **Задача 5.3 — Версионировать кэш** (S)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Cache/ParseCache.cs
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - tests/PdfInsight.Tests/FileParseCacheTests.cs
    - Что сделать: добавить в ключ кэша версию схемы парсера и значимые настройки (пороги скоринга, DPI, режим таблиц), чтобы изменение логики инвалидировало старые записи; тест на инвалидацию при смене версии.

---

## Этап 6 — Честные тесты и эксплуатация (хвосты этапов 2–3, приоритет)

*Критерий: ни один тест не «зелёный» в пустоту; отсутствие Poppler даёт явный Skip, а не падение; health отражает реальное состояние; релиз даёт артефакты сборки.*

- [x] **Задача 6.1 — Убрать тест-заглушку и покрыть ретраи VLM** (S)
    - Навыки: writing-tests, koda-coder
    - Файлы:
        - tests/PdfInsight.Tests.Common/Support/FakeLlamaServer.cs
        - tests/PdfInsight.Tests/VlmClientTests.cs
    - Что сделать: расширить `FakeLlamaServer` последовательностью статусов (503 → 200); реальный тест `Extract_retries_on_transient_error` (вместо пустого тела); тест превышения `MaxResponseBodyBytes`.

- [x] **Задача 6.2 — Явный Skip при отсутствии Poppler** (S)
    - Навыки: writing-tests
    - Файлы:
        - tests/PdfInsight.Tests/PdfRendererTests.cs
        - tests/PdfInsight.Tests/VlmPipelineTests.cs
        - tests/PdfInsight.McpServer.Tests/McpToolTests.cs
        - tests/PdfInsight.Tests.Common/Support/PopplerLocator.cs
    - Что сделать: убрать мёртвый код `if (poppler is null) return;`; использовать явный пропуск (xunit skip-атрибут/`Assert.Skip`), чтобы тесты не падали и не «проходили в пустоту».

- [x] **Задача 6.3 — Тесты на новую безопасность и утилиты** (M)
    - Навыки: writing-tests
    - Файлы:
        - tests/PdfInsight.Tests/FileAccessPolicyTests.cs (новый)
        - tests/PdfInsight.Tests/VlmConcurrencyLimiterTests.cs (новый)
        - tests/PdfInsight.Tests/TableDetectorTests.cs (новый)
        - tests/PdfInsight.Tests/PdfTextExtractorTests.cs
    - Что сделать: покрыть `FileAccessPolicy`, `VlmConcurrencyLimiter`, `TableDetector`, `DocumentInfo` (метаданные), лимит `PageRangeParser`.

- [x] **Задача 6.4 — Наблюдаемость и graceful shutdown** (M)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.McpWeb/Program.cs
        - src/PdfInsight.McpWeb/appsettings.json
        - src/PdfInsight.McpServer/Program.cs
        - docker/Dockerfile.web
    - Что сделать: health-проверки с реальной диагностикой (доступность VLM, наличие `pdftoppm`); структурированное логирование (JSON) для HTTP-транспорта; graceful shutdown; валидация опций на старте (`ValidateOnStart`).

- [x] **Задача 6.5 — Контейнеры и релизные артефакты** (M)
    - Навыки: koda-coder, github-cli
    - Файлы:
        - docker/Dockerfile.web
        - docker/docker-compose.yml
        - .github/workflows/release.yml
        - .github/workflows/ci.yml
    - Что сделать: non-root пользователь, healthcheck и лимиты ресурсов в compose; не публиковать порт llama (8081) наружу; в релизе — артефакты сборки (self-contained zip win-x64/linux-x64) вместо только образа; заменить устаревший `actions/create-release@v1`.

---

## Этап 7 — Развитие продукта (хвосты этапа 4)

*Критерий: таблицы реально отдаются таблицами, языковая подсказка доходит до VLM, репозиторий без мусора.*

- [x] **Задача 7.1 — Завершить детекцию таблиц** (M)
    - Навыки: research, koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Parsing/MarkdownRenderer.cs
        - src/PdfInsight.Core/Parsing/TableDetector.cs
        - src/PdfInsight.Core/Scoring/ConfidenceScorer.cs
        - tests/PdfInsight.Tests/TableDetectorTests.cs
        - tests/PdfInsight.Tests/MarkdownRendererTests.cs
    - Что сделать: рендерить `TableGuess`-блоки настоящими Markdown-таблицами (колонки по выравниванию), учесть таблицы в уверенности страницы, тесты на фикстуре с колонками.

- [x] **Задача 7.2 — Подключить языковую подсказку** (S)
    - Навыки: koda-coder, writing-tests
    - Файлы:
        - src/PdfInsight.Core/Routing/PageRouter.cs
        - src/PdfInsight.Core/Parsing/PdfTextExtractor.cs
        - src/PdfInsight.Core/Pipeline/PdfParsePipeline.cs
        - tests/PdfInsight.Tests/PageRouterTests.cs
    - Что сделать: либо использовать `DetectScript` для языковой подсказки в VLM-инструкции и заполнить `DocumentInfo.Language`, либо удалить мёртвый код (решение по продуктовой ценности).

- [x] **Задача 7.3 — Гигиена репозитория** (S)
    - Навыки: koda-coder
    - Файлы:
        - tools/pdf_ai_ocr.py, tools/pdf_to_latex_ocr.py (неотслеживаемые)
        - высшая_математика_полная.md (неотслеживаемая)
        - ROADMAP_PROGRESS.md
    - Что сделать: решить судьбу python-утилит и выходного md (закоммитить в `tools/` с README или удалить); синхронизировать `ROADMAP_PROGRESS.md` с фактическим состоянием.
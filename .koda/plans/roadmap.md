# PdfInsight — план развития

План составлен по итогам аудита решения (ядро, транспорты, тесты, инфраструктура).
Подтверждённые решения:

- политика доступа к файлам регулируется **для обоих сценариев** (stdio и HTTP);
- нужен **релизный артефакт** (образ в registry + артефакты сборки);
- **приоритет — эксплуатация** (этап эксплуатации поднят выше продуктового).

Порядок этапов: 0 (ядро) → 1 (безопасность) → 2 (тесты/CI) → 3 (эксплуатация, приоритет) → 4 (продукт).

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
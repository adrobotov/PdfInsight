# PdfInsight — анализ проектов решения и планы развития

**Дата:** 2026-12-22  
**Состояние:** 167/167 тестов проходят (149 — ядро, 7 — stdio, 11 — web).  
**Важно:** в рабочем дереве есть незакоммиченные изменения этапов 5–7 и транспортной
безопасности `McpWeb`. Планы ниже считают их частью текущего состояния; перед стартом
новой волны изменения стоит зафиксировать коммитом.

## 1. Карта решения

| Проект | Тип | Зависит от | Роль |
| --- | --- | --- | --- |
| `src/PdfInsight.Core` | библиотека | PdfPig | Парсинг, скоринг, рендер, VLM-клиент, кэш, сравнение |
| `src/PdfInsight.McpServer` | exe | Core | stdio-транспорт MCP: инструменты, DI, health-классы |
| `src/PdfInsight.McpWeb` | web | Core, McpServer | HTTP-транспорт MCP, security-middleware, health |
| `tests/PdfInsight.Tests` | xunit | Core, Tests.Common | Тесты ядра |
| `tests/PdfInsight.Tests.Common` | библиотека | — | Fake VLM, генератор PDF, конструктор пайплайна |
| `tests/PdfInsight.McpServer.Tests` | xunit | McpServer, Tests.Common | Тесты инструментов |
| `tests/PdfInsight.McpWeb.Tests` | xunit | McpWeb, Tests.Common | Тесты HTTP-хоста и security |
| `tools/extract-book` | exe (вне slnx) | — (HTTP-клиент) | Пакетное извлечение книги в Markdown |

## 2. Сводка приоритетов

| Приоритет | Смысл | Проекты |
| --- | --- | --- |
| **P0** | Безопасность, корректность данных, эксплуатационные баги | Core, McpWeb, тесты |
| **P1** | Архитектура, надёжность, наблюдаемость, качество тестов | Core, McpServer, McpWeb, тесты, CLI, CI |
| **P2** | Продуктовые возможности, масштабирование, релизная зрелость | Core, McpWeb, CLI, инфраструктура |

---

## 3. PdfInsight.Core

### Текущее состояние Core

Сильные стороны: чёткое разделение слоёв, PdfPig без внешних сервисов для `fast`,
эвристический скоринг, версионирование кэша, ретраи VLM, глобальный лимитер,
политика доступа к файлам, 149 тестов.

### Ключевые находки Core

1. **TTL кэша проверяется только при записи.** `FileParseCache.TryReadAsync`
   возвращает просроченную запись, если после истечения TTL не было новых записей
   (`Cache/ParseCache.cs`).
2. **Ключ кэша неполон.** `BuildScoringVariant` (`Pipeline/PdfParsePipeline.cs`)
   не включает `Vlm.Model`, `Temperature`, `MaxTokens`, `SendScannedPagesToVlm` и
   `Routing.MinTextChars` — их изменение вернёт устаревший результат.
3. **`InspectRegionAsync` рендерит PNG до проверки `Vlm:Enabled`.** При выключенном
   VLM и отсутствии Poppler пользователь получит ошибку рендера вместо понятного
   «VLM is disabled» (`Pipeline/PdfParsePipeline.cs:181-193`).
4. **Health-probe VLM использует общий timeout 600 с.** `VlmClient.IsAvailableAsync`
   ходит через `HttpClient` с `Timeout = TimeoutSeconds`; при недоступном сервере
   проверка может висеть минуты (`Vlm/VlmClient.cs:26,30-47`).
5. **Политика доступа к файлам.** Сравнение всегда `OrdinalIgnoreCase` (на Linux
   пути регистрозависимы — можно разрешить чужой каталог); symlink/reparse point не
   резолвится, поэтому ссылка внутри allowed-каталога на файл снаружи обходит
   проверку (`Security/FileAccessPolicy.cs:58-76`).
6. **Сводка не видит сбоев.** `PagesFailed` считает `page.Error != null`, но
   `ParseAsync` никогда не выставляет `Error` — счётчик всегда 0
   (`Pipeline/PdfParsePipeline.cs:689-712`).
7. **Скоринг не пересчитывается после `MojibakeRepairer`.** Текст исправляется, а
   `Confidence`, `DigitRatio`, `Flags` остаются от исходного блока
   (`Pipeline/PdfParsePipeline.cs:410-420`).
8. **Повторные открытия PDF.** `GetPageCount`, `Extract`, `ComputeSha1`, затем
   `GetPageHeights` в hybrid/diff; при этом `ExtractedPage` уже содержит `Height`.
9. **`PdfParsePipeline` — 713 строк** и совмещает оркестрацию, кэш, VLM-ремонт,
   diff, сохранение PNG и сборку сводки.
10. **VLM-ремонт блоков добавляет текст в конец страницы**, а не заменяет проблемный
    блок по bbox — возможны дубли (`Pipeline/PdfParsePipeline.cs:541-560`).
11. **`VlmClient` не проверяет `finish_reason`**: обрезанный по `max_tokens` ответ
    принимается как полный; ретраи с фиксированной задержкой, без backoff/jitter и
    без `Retry-After`.
12. **`TableDetector` дублирует `GroupIntoLines` из `BlockBuilder`**; нет детекции
    колонок, колонтитулов, сносок и списков; таблицы с 2 колонками или 2 строками
    не детектируются.
13. **`DocumentInfo.Language` получает письменность** (`cyrillic`/`latin`), а не язык.

### План развития Core

| ID | Приоритет | Задача | Критерий готовности |
| --- | --- | --- | --- |
| CORE-1 | P0 | Проверять TTL в `TryReadAsync`: просроченный файл → `null` + удаление | Тест: запись → состарить файл → чтение возвращает `null` без промежуточной записи |
| CORE-2 | P0 | Включить в вариант ключа кэша все значимые опции (`Vlm.Model`, `Temperature`, `MaxTokens`, `SendScannedPagesToVlm`, `Routing.MinTextChars`) | Тест: изменение каждого параметра меняет `FileName`/инвалидирует кэш |
| CORE-3 | P0 | Проверять `Vlm:Enabled` до `GetPageHeight`/`RenderPageAsync` в `InspectRegionAsync` | Тест: при `Enabled=false` ошибка «VLM is disabled», рендер не вызывается |
| CORE-4 | P0 | Отдельный короткий таймаут для `IsAvailableAsync` (`Vlm:HealthTimeoutSeconds`, по умолчанию 3–5 с) | Тест: фейковый «молчащий» сервер → `false` за ≤ N с |
| CORE-5 | P0 | `FileAccessPolicy`: учёт ОС при сравнении путей; резолвинг symlink/reparse point; запрет выхода за allowed | Тесты: регистр на Linux, symlink из allowed наружу, несуществующий путь |
| CORE-6 | P0 | Правдивая сводка: выставлять `Error`/`PagesFailed` при сбоях извлечения/ремонта либо явно переопределить семантику | Тест: сбойная страница → `PagesFailed=1` и `Error` заполнен |
| CORE-7 | P1 | Пересчитывать скоринг после `MojibakeRepairer` (или применять ремонт до скоринга) | Тест: mojibake-блок после ремонта имеет консистентные `Flags`/`Confidence` |
| CORE-8 | P1 | Убрать повторные открытия PDF: использовать `PageCount` из `Extract` и `ExtractedPage.Height` | Тест/профайл: fast — одно открытие, hybrid/diff — без лишнего `GetPageHeights` |
| CORE-9 | P1 | Разбить `PdfParsePipeline` на сервисы: `ParseService`, `VlmRepairService`, `RegionInspectionService`, `DiffService`, `TempPngStore`, `ResultSummarizer`; фасад сохранить | Публичные контракты сохранены, все тесты зелёные, файлы < ~250 строк |
| CORE-10 | P1 | `VlmClient`: экспоненциальный backoff + jitter, `Retry-After`, проверка `finish_reason == "length"`; вынести `MaxAttempts`/`RetryDelayMs` в `appsettings.json` и docs | Тесты: 503→200 с растущей задержкой, `Retry-After`, `finish_reason=length` → ошибка, 4xx без ретрая |
| CORE-11 | P1 | Общий `LineGrouper`; детекция двухколоночного текста и правильный порядок чтения; пометка колонтитулов/сносок | Golden-тесты на двухколоночном PDF; дублирование `GroupIntoLines` удалено |
| CORE-12 | P1 | VLM-ремонт блоков: заменять/слиять проблемный блок по bbox, не дублировать текст, оценивать уверенность после ремонта | Тест: hybrid с одним low-confidence блоком не содержит дублей, `low_confidence_blocks` уменьшается |
| CORE-13 | P2 | Компактный/пагинированный ответ `parse_pdf`: `include_blocks`, `include_markdown`, `max_chars`/`page_size`, флаг `truncated` | Тест: большой PDF не превышает лимит, контракт обратно совместим |
| CORE-14 | P2 | Разделить `Language` и `Script`: определить язык (ru/en/…), письменность оставить для промпта | Тест: русский текст → `Language=ru`, `Script=cyrillic` |
| CORE-15 | P2 | Расширить `ConfidenceScorer`: replacement/control chars, словарные признаки, калибровка на golden-корпусе, учёт VLM logprobs | Метрики precision/recall на корпусе, тесты на новые признаки |
| CORE-16 | P2 | Структура документа: outline/закладки, ссылки, аннотации, изображения; инструмент `get_document_structure` | Тест на PDF с закладками/ссылками, контракт в docs |
| CORE-17 | P2 | Лимит temp-PNG по размеру/количеству, глобальный лимитер рендера, кэш PNG для diff/hybrid | Тесты: лимит соблюдается, параллельные рендеры ограничены |

---

## 4. PdfInsight.McpServer

### Текущее состояние McpServer

Тонкий stdio-хост: общие инструменты, `AddPdfInsightCore`, логирование в stderr,
`ValidateOnStart` для `Vlm:BaseUrl`. 7 тестов инструментов.

### Ключевые находки McpServer

1. **Инструменты и health-классы живут в exe-проекте**, из-за чего `McpWeb`
   вынужден ссылаться на exe и держать костыль `_ExcludeServerAppSettings`
   (NETSDK1152). Health-классы в `McpServer` при этом используются только `McpWeb`.
2. **Нет MCP progress notifications** для долгих операций (`parse_pdf` hybrid,
   `diff_engines`) — клиент видит «зависание».
3. **Ошибки инструментов — только текст**; нет структурированных кодов для
   программной обработки (`FILE_NOT_FOUND`, `ACCESS_DENIED`, `VLM_UNAVAILABLE`…).
4. **Валидируется только `Vlm:BaseUrl`**; `Scoring`, `Rendering`, `Pipeline`,
   `Cache`, `FileAccess` могут быть настроены некорректно до первого запроса.
5. **Нет e2e-теста stdio-протокола** (запуск процесса, handshake, `tools/list`,
   `tools/call`) — тесты вызывают инструменты напрямую.
6. **`appsettings.json` дублируется** с `McpWeb` вручную и уже может расходиться.

### План развития McpServer

| ID | Приоритет | Задача | Критерий готовности |
| --- | --- | --- | --- |
| SRV-1 | P1 | Выделить библиотеку `PdfInsight.McpTools` (Tools, Health, Hosting/DI, ToolResult, ToolJson); `McpServer` и `McpWeb` — тонкие хосты | `McpWeb` не ссылается на exe; target `_ExcludeServerAppSettings` удалён; сборка/тесты зелёные |
| SRV-2 | P1 | MCP progress notifications для `parse_pdf`/`diff_engines` + логирование прогресса | Клиент получает progress-уведомления; e2e-тест |
| SRV-3 | P1 | Структурированные ошибки: JSON `{code, message, details}` в `CallToolResult` с маппингом исключений; читаемый текст сохранить | Тесты на каждый тип исключения; контракт в docs |
| SRV-4 | P1 | Валидация всех секций опций на старте (`ValidateOnStart` + разумные диапазоны) | Тесты: некорректные значения падают при старте с понятным сообщением |
| SRV-5 | P2 | e2e stdio-тест: запуск собранного сервера, `initialize` → `tools/list` → `tools/call parse_pdf`; проверка, что логи не попадают в stdout | Тест в `McpServer.Tests` или отдельном проекте |
| SRV-6 | P2 | Единый источник конфигурации по умолчанию (общий defaults-файл/генерация), убрать ручное дублирование | Различие appsettings только в транспортных секциях (`Security`) |
| SRV-7 | P2 | Плагинность VLM-бэкендов/fallback (llama-server + альтернативный OCR), выбор модели на запрос | Интерфейс `IVlmEngine`, fake в тестах, конфиг |

---

## 5. PdfInsight.McpWeb

### Текущее состояние McpWeb

Bearer-токен, CORS, HTTPS-редирект, лимиты Kestrel, JSON-логи, graceful shutdown,
stateful streamable HTTP с `Mcp-Session-Id`. 11 тестов, включая security и
`parse_pdf` end-to-end.

### Ключевые находки McpWeb

1. **Один `/health` на liveness и readiness.** При включённом VLM и недоступном
   llama-server health возвращает 503, и Docker healthcheck считает контейнер
   больным, хотя `fast`-режим продолжает работать. Нужны раздельные `/health/live`
   и `/health/ready`.
2. **Открытый `/mcp` по умолчанию в Production.** `Security:ApiKey = null` — нет
   предупреждения/запрета; в контейнере без `PDFINSIGHT_API_KEY` эндпоинт открыт.
3. **Stateful-only (`Stateless = false`)** — за балансировщиком нужна sticky
   sessions; нет опции stateless-режима для горизонтального масштабирования.
4. **Нет rate limiting** на `/mcp` (только `MaxConcurrentConnections = 100`).
5. **Нет метрик** (только JSON-логи) и явного аудита вызовов (кто, инструмент,
   файл, результат).
6. **`WebSecurityOptions` не валидируется**: длина `ApiKey`, диапазон `HttpsPort`,
   `*` в CORS при включённой аутентификации.
7. **Нет способа загрузить PDF по HTTP** — файл должен уже лежать в разрешённом
   каталоге на сервере, что неудобно для удалённых клиентов.
8. **`McpWeb.csproj` без `TreatWarningsAsErrors`** (в Core и McpServer он есть);
   `FormOptions.MultipartBodyLengthLimit` настроен, хотя multipart пока не
   используется.
9. **Зависимость от exe `McpServer`** — см. SRV-1.

### План развития McpWeb

| ID | Приоритет | Задача | Критерий готовности |
| --- | --- | --- | --- |
| WEB-1 | P0 | Разделить `/health/live` (процесс жив, 200) и `/health/ready` (VLM/Poppler); Docker healthcheck — live, балансировщик — ready | Тесты: VLM down → live 200, ready 503; VLM disabled → ready 200 |
| WEB-2 | P0 | Защита от случайно открытого `/mcp` в Production: флаг `Security:RequireApiKey` (fail-fast) и предупреждение в лог при пустом ключе | Тест: Production + пустой ApiKey + RequireApiKey → старт падает; без флага — warning |
| WEB-3 | P1 | Опция транспорта `Mcp:Stateless` + документация про sticky sessions/распределённые сессии | Тест: stateless-запрос без `Mcp-Session-Id` работает; docs обновлены |
| WEB-4 | P1 | Rate limiting на `/mcp` (token bucket на IP/ключ), настраиваемые лимиты, 429 + `Retry-After` | Тесты: превышение → 429; конфиг описан |
| WEB-5 | P1 | Наблюдаемость: OpenTelemetry/Prometheus-метрики (вызовы, длительность, ошибки, VLM-лимитер, кэш), correlation id, аудит-лог | `/metrics` или OTLP-экспорт; тест на аудит; docs |
| WEB-6 | P1 | Валидация `WebSecurityOptions` (длина ключа, порт, `*` в CORS при auth) | Тесты на валидацию и предупреждения |
| WEB-7 | P2 | Загрузка PDF по HTTP (`upload_pdf`/`parse_pdf_upload`): multipart/base64, лимит размера, временное хранилище, очистка | e2e-тест загрузки и парсинга; лимит → 413 |
| WEB-8 | P2 | `TreatWarningsAsErrors` в csproj, общие анализаторы; убрать/актуализировать неиспользуемые лимиты multipart | Сборка с `-warnaserror` зелёная |
| WEB-9 | P2 | Настраиваемый таймаут выполнения MCP-запроса (с учётом долгих VLM) и лимит одновременных сессий | Тесты на таймаут/лимит; docs |

---

## 6. Тестовые проекты

### Текущее состояние тестов

| Проект | Тестов | Покрытие |
| --- | --- | --- |
| `PdfInsight.Tests` | 149 | Ядро: парсинг, скоринг, сравнение, кэш, пайплайн, VLM, таблицы, Mojibake |
| `PdfInsight.Tests.Common` | — | `FakeLlamaServer`, `MinimalPdfBuilder`, `TestPipeline`, `PopplerLocator` |
| `PdfInsight.McpServer.Tests` | 7 | Инструменты stdio-сервера |
| `PdfInsight.McpWeb.Tests` | 11 | Security, handshake, tools/list, `parse_pdf` через HTTP |

### Ключевые находки тестов

1. **Нет тестов на P0-находки:** TTL при чтении кэша (есть только eviction on
   write), неполный ключ кэша, порядок проверки `Vlm:Enabled` в `InspectRegion`,
   health-таймаут VLM, symlink/регистр в `FileAccessPolicy`, `PagesFailed`,
   пересчёт скоринга после Mojibake.
2. **`Tool_call_returns_a_json_payload` проверяет только статус-код**, а не
   JSON-RPC-тело/isError (`McpEndpointTests.cs`).
3. **Нет e2e-теста stdio-протокола** и тестов health-проверок/`RequireHttps`.
4. **Нет golden-корпуса** реальных PDF: многоколоночных, с таблицами 2/3 колонок,
   колонтитулами, формулами, сканами. Синтетический `MinimalPdfBuilder` ловит
   только базовые регрессии.
5. **Нет покрытия кода, бенчмарков и нагрузочных тестов.**

### План развития тестов

| ID | Приоритет | Задача | Критерий готовности |
| --- | --- | --- | --- |
| TEST-1 | P0 | Тесты на все P0-находки (CORE-1…6, WEB-1…2) | Каждая P0-задача закрыта падающим до реализации и зелёным после тестом |
| TEST-2 | P1 | Улучшить HTTP-тесты: проверять JSON-RPC-тело/isError, а не только статус; добавить e2e stdio-тест | Тесты ловят поломку протокола, а не только 500 |
| TEST-3 | P1 | Golden-корпус PDF (двухколоночный, таблицы 2/3 колонок, колонтитулы, скан, формулы) + снапшот-тесты качества | Корпус в `tests/fixtures`, тесты на markdown/таблицы/порядок чтения |
| TEST-4 | P1 | Тесты `VlmHealthCheck`/`PopplerHealthCheck`, `/health/live` и `/health/ready`, `RequireHttps`, rate limiting, `Stateless` | Покрытие новых WEB-задач |
| TEST-5 | P2 | Покрытие (coverlet) + порог для Core (например, 80%), BenchmarkDotNet для `BlockBuilder`/`TextComparer`/`TableDetector`, нагрузочный тест конкурентных вызовов | Отчёт покрытия в CI, бенчмарки запускаются вручную |
| TEST-6 | P2 | `Tests.Common`: fake VLM с задержками/стримингом/ошибками, генератор многоколоночных и табличных PDF, helper для golden-файлов | Хелперы используются новыми тестами, дублирование фикстур уменьшено |

---

## 7. tools/extract-book (вне решения)

### Ключевые находки extract-book

1. Проект не входит в `PdfInsight.slnx`, тестов нет, логика в top-level statements.
2. В VLM-режиме **нет автоматического resume**: комментарий обещает пропуск
   готовых страниц, но цикл всегда идёт с `from` и перезаписывает файл; есть только
   ручной `--start`.
3. **Нет ретраев** при сетевых ошибках/5xx; при истечении `Mcp-Session-Id` сессия
   не пересоздаётся.
4. **Наивный SSE-парсер**: берётся первая строка `data:`; многострочные `data:` и
   несколько событий в ответе сломают разбор.
5. Нет `--help`, валидации аргументов, отмены по Ctrl+C; `--batch` разбирается
   отдельно и только в fast-ветке.

### План развития extract-book

| ID | Приоритет | Задача | Критерий готовности |
| --- | --- | --- | --- |
| CLI-1 | P1 | Включить в решение (или отдельный sln) и вынести логику в тестируемые классы: аргументы, MCP-клиент, SSE-парсер, writer | Проект собирается с решением, есть unit-тесты |
| CLI-2 | P1 | Нормальный парсер аргументов (`System.CommandLine` или аналог): `--help`, валидация, `--batch` в общем парсере | Некорректные аргументы → понятная ошибка и код возврата ≠ 0 |
| CLI-3 | P1 | Ретраи с backoff, пересоздание сессии при 404/401 по `Mcp-Session-Id`, корректный SSE-парсер (многострочные `data:`, несколько событий) | Тесты с fake-сервером: 503→200, истёкшая сессия, multi-line SSE |
| CLI-4 | P2 | Авто-resume (файл прогресса/`.part`), пропуск готовых страниц, отмена по Ctrl+C, `--mode hybrid` | Прерванный запуск продолжает с места остановки |
| CLI-5 | P2 | Интеграционные тесты против in-memory `McpWeb` (`WebApplicationFactory`) или fake MCP-сервера | Тесты проходят без Docker и реального VLM |

---

## 8. Инфраструктура: CI, Docker, документация

| ID | Приоритет | Задача | Критерий готовности |
| --- | --- | --- | --- |
| INF-0 | P0 | Зафиксировать текущие незакоммиченные изменения этапов 5–7/security до старта новой волны | Чистое рабочее дерево, CI зелёный |
| INF-1 | P1 | CI: кэш NuGet, `dotnet format --verify-no-changes`/анализаторы, coverage-отчёт, `dotnet list package --vulnerable`, публикация TRX/coverage | Новые проверки в `ci.yml`, падение на предупреждениях/уязвимостях |
| INF-2 | P1 | Docker: лимиты ресурсов для `llama-cpp`, `read_only`/`no-new-privileges`/`cap_drop`, healthcheck на `/health/live`, проверка наличия curl в образе llama | `docker compose config` валиден, smoke-тест проходит |
| INF-3 | P2 | Release: self-contained артефакт `McpWeb` (zip) помимо Docker, SBOM, CHANGELOG, версия в `Directory.Build.props`/SourceLink | Новый тег публикует артефакты и SBOM |
| INF-4 | P2 | Документация: `SECURITY.md` (threat model), `docs/operations.md` (runbook, метрики, алерты), `CONTRIBUTING.md`, `CHANGELOG.md`; синхронизировать счётчики тестов | Документы добавлены, ссылки из README/index актуальны |

---

## 9. Волны выполнения

### Волна 0 — стабилизация (P0)

- INF-0: зафиксировать текущее рабочее дерево.
- CORE-1…CORE-6 + тесты TEST-1.
- WEB-1, WEB-2.
- Критерий выхода: все P0-задачи закрыты, тесты на них зелёные, `/health`
  разделён, кэш не отдаёт протухшее, доступ к файлам не обходится.

### Волна 1 — архитектура и эксплуатация (P1)

- SRV-1: выделить `PdfInsight.McpTools`; убрать зависимость `McpWeb` от exe.
- CORE-8…CORE-12; SRV-2…SRV-4; WEB-3…WEB-6.
- TEST-2…TEST-4; CLI-1…CLI-3; INF-1, INF-2.
- Критерий выхода: `PdfParsePipeline` разбит, прогресс и структурированные ошибки
  MCP работают, есть метрики/rate limiting/валидация опций, e2e stdio и golden-тесты.

### Волна 2 — продукт и зрелость (P2)

- CORE-13…CORE-17; SRV-5…SRV-7; WEB-7…WEB-9.
- TEST-5, TEST-6; CLI-4, CLI-5; INF-3, INF-4.
- Критерий выхода: компактные/пагинированные ответы, структура документа, загрузка
  PDF по HTTP, надёжный CLI с resume, релизные артефакты и операционная документация.

---

## 10. Что не делаем сейчас (YAGNI)

- Собственный OCR/ML-движок — используем VLM и текстовый слой.
- REST API и веб-UI поверх MCP.
- Полноценная мультиарендность/OAuth/роли — пока достаточно bearer-токена и аудита.
- Распределённый кэш/БД — файлового кэша хватает до многопользовательской нагрузки.
- Поддержка DOCX/EPUB и других форматов — фокус на PDF.
- Автоматическое масштабирование stateful-сессий — сначала stateless/affinity и
  документация.

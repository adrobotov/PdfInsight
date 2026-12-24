# Changelog

Формат основан на [Keep a Changelog](https://keepachangelog.com/ru/1.1.0/),
версия проекта следует [Semantic Versioning](https://semver.org/lang/ru/).
Версия задаётся в `Directory.Build.props`.

## [Unreleased]

## [1.0.0] - 2026-12-24

### Added

- Режим `vlm` в `parse_pdf`: каждая страница рендерится и вычитывается только
  VLM-моделью, без текстового слоя (`VlmTranscriptionService`). Требует
  `Vlm:Enabled=true`; при выключенном VLM режим отклоняется с `invalid_operation`.
- Источник документа по URL: параметр `url` во всех четырёх инструментах
  (`parse_pdf`, `inspect_region`, `diff_engines`, `get_document_structure`).
  `RemoteFetchService` скачивает PDF в `Fetch:Directory` с лимитами размера,
  суммарного объёма и таймаута, проверяет каждый редирект и отказывает
  приватным/loopback адресам (SSRF).
- Скачанные файлы переиспользуются в пределах `Fetch:TtlHours`, поэтому
  повторный вызов с тем же URL попадает в кэш парсинга.
- MCP-ссылка `resource_link` (`pdfinsight://cached/{sha1}`) в ответе
  `parse_pdf` и ресурс `Cached parse result`, отдающий полный результат.
- Пакетные PowerShell-скрипты для разбора примеров в `input/`:
  `run-input-batch.ps1` (последовательный `parse_pdf` с выбором режима, по markdown
  на файл и сводный отчёт), `run-input-diff.ps1` (последовательный `diff_engines`
  с вердиктами по страницам) и общий модуль JSON-RPC/stdio `McpStdio.ps1`.
  Документация по скриптам — в `scripts/README.md`.
- Ядро: `PdfParsePipeline` с режимами `fast`, `hybrid`, `vlm`; разбиение на
  этапы, повторное открытие PDF, TTL/размерный лимит кэша, полный ключ кэша.
- Скоринг уверенности блоков, определение языка и письменности, группировка
  строк и колонок, ремонт блоков, `TextComparer` с вердиктами.
- Структура документа: `get_document_structure` (закладки, ссылки, аннотации,
  изображения) и компактный режим ответов.
- VLM: `VlmClient` с backoff/retry и таймаутами, `IVlmEngine` как плагинная
  абстракция, `VlmConcurrencyLimiter`, `VlmPrompts`, `VlmRepairService`,
  `DiffService`, `RegionInspectionService`.
- Рендер: `PdfRenderer`, `RenderConcurrencyLimiter`, `TempPngStore` с TTL,
  лимитами количества и размера, `PngCache` для `diff_engines`/`hybrid`.
- Безопасность: `FileAccessPolicy` (`AllowedDirectories`), bearer-токен,
  HTTPS-редирект, CORS allowlist, rate limiting, лимиты загрузки и сессий.
- HTTP-хост: `/api/upload` для загрузки PDF, таймаут MCP-запроса (504) и
  лимит сессий (503), `/health/live`, `/health/ready`, `/metrics`,
  correlation id и аудит-лог.
- Общая конфигурация `appsettings.shared.json` и переменные `PDFINSIGHT_*`.
- CLI `tools/extract-book`: режимы `fast`, `hybrid`, `vlm`, авто-resume
  (`.progress`), пропуск готовых страниц, отмена по Ctrl+C.
- Бенчмарки `tests/PdfInsight.Benchmarks`, порог покрытия ядра 80% в CI.
- Release: self-contained zip для `McpServer` и `McpWeb` (win-x64, linux-x64),
  Docker-образы, SBOM (SPDX), SourceLink и единая версия.
- Документация: `SECURITY.md`, `docs/operations.md`, `CONTRIBUTING.md`,
  `CHANGELOG.md`, runbook и раздел об эксплуатации.

### Changed

- Логика MCP-инструментов вынесена в `PdfInsight.McpTools`; `McpServer` и
  `McpWeb` используют общий набор инструментов.
- `VlmClient` скрыт за `IVlmEngine`; лимиты рендера и кэш PNG подключаются
  через DI.
- Конфигурация разделена на общие секции и транспортные секции хостов.

### Fixed

- stdio-хост (`McpServer`) запускается без настройки `FileAccess` и сразу читает
  файлы: политика по умолчанию выключена в `src/PdfInsight.McpServer/appsettings.json`
  (в `McpWeb` по-прежнему fail-safe deny).
- Аргумент `path` принимает путь в кавычках (как вставляет «Копировать как путь»
  в Проводнике Windows): окружающие кавычки и пробелы снимаются до проверки файла.
- stdout stdio-сервера содержит только валидные JSON-RPC строки.
- `/api/upload` возвращает 400 на некорректный multipart и 413 на превышение
  лимита.
- Валидация опций (`MaxParallelRender`, `TempPng*`, `MaxConcurrentSessions`,
  `SessionIdleTimeoutSeconds`) отсекает некорректные значения на старте.

### Security

- Проверка путей в `FileAccessPolicy`, константное сравнение API-ключа,
  защита `/mcp` в Production, лимиты на загрузку и конкурентные запросы.

[Unreleased]: https://github.com/adrobotov/PdfInsight/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/adrobotov/PdfInsight/releases/tag/v1.0.0

# Участие в разработке PdfInsight

## Требования

- .NET SDK 10.0
- Poppler (`pdftoppm`) в `PATH` — для тестов рендера и режимов с VLM
- (опционально) Docker — для сетевого сценария и контейнерных тестов

## Сборка и тесты

```powershell
dotnet build PdfInsight.slnx -c Release -warnaserror   # 0 ошибок, 0 предупреждений
dotnet test PdfInsight.slnx                            # 349 тестов, без Docker и реального VLM
```

- Тесты VLM-пути используют встроенный `FakeLlamaServer`, реальная модель не нужна.
- Тесты, требующие `pdftoppm`, автоматически пропускаются, если Poppler не найден.
- Порог покрытия ядра — 80% line (проверяется в CI, фактически ~90%).
- Бенчмарки: `dotnet run -c Release --project tests/PdfInsight.Benchmarks`.

## Правила кода

- Nullable reference types включены; в `src/` и `McpWeb` действует
  `TreatWarningsAsErrors` — сборка с предупреждениями не принимается.
- Комментарии и XML-doc — на английском; пользовательская документация и
  сообщения CLI — на русском.
- Публичные типы и нетривиальные решения сопровождаются XML-комментариями.
- Минимальные изменения: не рефакторить соседний код без необходимости.
- Секреты не коммитить: ключи и пароли задаются через переменные окружения
  `PDFINSIGHT_*`.
- Комментарии к коммитам — в стиле Conventional Commits (`feat:`, `fix:`, `test:`, `docs:`).

## Тесты

- Новое поведение покрывается тестами (xunit); для багов — сначала
  воспроизводящий тест.
- Тесты проверяют наблюдаемые результаты (код возврата, вывод, HTTP-статус,
  содержимое файлов), а не внутренние вызовы.
- Общие хелперы — в `tests/PdfInsight.Tests.Common` (`FakeLlamaServer`,
  `MinimalPdfBuilder`, `TestPipeline`, `PopplerLocator`).
- Проект `PdfInsight.Tests` намеренно не ссылается на серверные проекты
  (см. `docs/architecture.md`).
- Интеграционные тесты HTTP-хоста — через `WebApplicationFactory<Program>`,
  CLI — против in-memory `McpWeb` или fake MCP-сервера.

## Документация

- Изменение поведения или конфигурации отражать в `docs/` и `README.md`.
- История версий — в [CHANGELOG.md](CHANGELOG.md) (формат Keep a Changelog).
- Проблемы безопасности — по правилам [SECURITY.md](SECURITY.md), не в публичный issue.

## Процесс

1. Ветка от `main` с говорящим именем.
2. Сборка `-warnaserror` и все тесты зелёные.
3. Обновить `CHANGELOG.md` в разделе `Unreleased` при пользовательских изменениях.
4. Pull request с описанием изменения и результатов проверок.

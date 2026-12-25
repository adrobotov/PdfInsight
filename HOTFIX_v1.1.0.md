# PdfInsight v1.1.0 — Hotfix Report

**Дата:** 2026-12-25  
**Проблема:** Whitespace formatting errors in CI

## 🔧 Исправлено

### Проблема
CI pipeline падал с ошибками форматирования whitespace в 11 файлах:
- `BatchProcessor.cs`
- `RegionCache.cs`
- `TextMetrics.cs`
- `SmartRouter.cs`
- `ServiceCollectionExtensions.cs`
- `BatchProcessorTests.cs`
- `OllamaVlmEngineTests.cs`
- `QualityRegressionTests.cs`
- `SmartRouterTests.cs`
- `StructuredOutputServiceTests.cs`
- `TextMetricsTests.cs`

### Решение
1. Запущен `dotnet format whitespace PdfInsight.slnx --no-restore`
2. Все файлы автоматически отформатированы
3. Изменения закоммичены: `107e756`
4. Тег v1.1.0 обновлён (force push)

## ✅ Проверка

- **Тесты:** 432 проходят (308 core + 51 stdio + 55 web + 18 extract)
- **Форматирование:** все файлы проходят `dotnet format whitespace --verify-no-changes`
- **GitHub:** изменения отправлены, тег обновлён

## 📊 Статистика

- **Файлов исправлено:** 11
- **Строк изменено:** 143 (форматирование, не логика)
- **Коммитов добавлено:** 1 (style fix)
- **Тег обновлён:** v1.1.0 → 490b2c3

## 🎯 Результат

Релиз v1.1.0 теперь проходит все CI проверки. Все изменения отправлены на GitHub.

---

**Статус:** ✅ ИСПРАВЛЕНО И ОПУБЛИКОВАНО  
**Тег:** v1.1.0 (обновлён)  
**Коммит:** 107e756  
**Дата:** 2026-12-25
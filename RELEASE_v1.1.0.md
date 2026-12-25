# PdfInsight v1.1.0 — Release Notes

**Дата релиза:** 2026-12-25  
**Статус:** ✅ Стабильный релиз

## 🎉 Обзор релиза

Релиз v1.1.0 полностью завершает roadmap-v2, добавляя измеримость качества, асинхронную обработку, учёт стоимости VLM и платформенные возможности. Этоmajorное обновление превращает PdfInsight из базового PDF парсера в полноценную платформу для обработки документов с AI.

## ✨ Ключевые возможности

### 1. Измеримость качества (Этап 8)
- **CER/WER метрики** — вычисление Character Error Rate и Word Error Rate
- **Quality regression тесты** — автоматическое отслеживание деградации
- **Golden reference fixtures** — эталонные данные для сравнения

### 2. Асинхронная обработка (Этап 9)
- **Job model** — управление фоновыми задачами через MCP
- **MCP-инструменты** — start_parse_job, get_job_status, list_jobs, cancel_job
- Большие документы (500+ страниц) не блокируют сессию

### 3. Учёт стоимости VLM (Этап 10)
- **VlmUsageTracker** — учёт токенов и времени VLM
- **VlmCallBudget** — ограничение количества VLM-вызовов на документ
- **SmartRouter** — умный роутинг на основе качества текста
- **RegionCache** — гранулярное кэширование по регионам страницы

### 4. Гигиена репозитория (Этап 11)
- Тестовые данные (4.94 MB) удалены из git трекинга
- Генератор фикстур по требованию
- Улучшенная структура репозитория

### 5. Платформенное развитие (Этап 12)
- **OllamaVlmEngine** — второй VLM-бэкенд (Ollama API)
- **StructuredOutputService** — структурированный вывод (text, table, form, key_value)
- **ExportService** — multi-format экспорт (Text, Markdown, LaTeX, HTML)
- **BatchProcessor** — параллельная обработка каталогов PDF

## 📊 Статистика

### Тестирование
- **432 теста** проходят (308 core + 51 stdio + 55 web + 18 extract)
- **+83 теста** за 2 дня разработки
- Все новые компоненты покрыты юнит-тестами

### Код
- **137 C# файлов** (+16 за 2 дня)
- **15,500+ строк кода** (+2,883 за 2 дня)
- **16 коммитов** за 2 дня

### Архитектура
- Разделение ответственности: каждый компонент имеет чёткую зону
- Тестируемость: все новые компоненты покрыты тестами
- Расширяемость: интерфейсы позволяют добавлять бэкенды/форматы
- Производительность: параллельная обработка, кэширование, бюджетирование

## 🔧 Технические детали

### Target Framework
- .NET 10.0

### Зависимости
- PdfPig 0.1.16 (PDF parsing)
- System.Text.Json (JSON serialization)
- Microsoft.Extensions.* (DI, Logging, Options)

### Совместимость
- Полностью обратно совместимо с v1.0.0
- Все существующие API сохранены

## 📝 Документация

- `CHANGELOG.md` — полный список изменений
- `ROADMAP_PROGRESS.md` — статус выполнения roadmap
- `PROGRESS_REPORT_FINAL_2026-12-25.md` — финальный отчёт
- `docs/configuration.md` — конфигурация системы

## 🚀 Установка

```bash
git clone <repository>
cd PdfInsight
dotnet build
dotnet test
```

## 🎯 Использование

### Базовый парсинг
```csharp
var pipeline = new PdfParsePipeline(...);
var result = await pipeline.ParseAsync("document.pdf");
```

### Асинхронная обработка
```csharp
var job = await jobService.StartJobAsync("document.pdf");
var status = await jobService.GetStatusAsync(job.Id);
```

### Батч-обработка
```csharp
var processor = new BatchProcessor(pipeline, logger);
var summary = await processor.ProcessDirectoryAsync("./pdfs");
```

### Экспорт
```csharp
var exporter = new ExportService();
var markdown = exporter.Export(content, ExportFormat.Markdown);
```

## 🔮 Планы на будущее

Возможные направления развития после v1.1.0:
- Облачные VLM бэкенды (OpenAI Vision, Anthropic Claude)
- REST API поверх MCP
- Web UI для управления задачами
- Поддержка additional форматов (DOCX, ODT)
- ML-based quality prediction

## 🙌 Благодарности

Разработано с использованием:
- Ollama Code (AI-assisted development)
- .NET 10 SDK
- PdfPig library
- xUnit testing framework

---

**Полный список изменений:** см. `CHANGELOG.md`  
**Тег релиза:** `v1.1.0`  
**Коммит:** `8d20a90`
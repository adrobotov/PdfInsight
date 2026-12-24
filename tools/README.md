# Скрипты для генерации тестовых данных

Эти скрипты создают тестовые PDF файлы в папке `input/` для тестирования OCR.

## Быстрый старт

```powershell
# Сгенерировать все тестовые данные
python tools/generate_all_fixtures.py
```

## Отдельные скрипты

### Генерация тестовых изображений
```powershell
python tools/generate_test_images.py
```
Создаёт PNG изображения с текстом, таблицами, формулами.

### Генерация детализированных PDF по сферам
```powershell
python tools/generate_detailed_domains.py
```
Создаёт 9 PDF файлов: sport, tech, science, business, medical, legal, education, social_media, tourism.

### Генерация тестовых PDF (таблицы, формулы, текст)
```powershell
python tools/generate_test_pdfs.py
```
Создаёт: table.pdf, formula.pdf, furniture.pdf, scanned-like.pdf, single-column.pdf, two-column.pdf.

### Комбинирование PDF
```powershell
python tools/combine_to_pdf.py
python tools/combine_detailed_domains.py
```
Объединяет несколько PDF в один документ.

## Использование сгенерированных файлов

После генерации все PDF файлы будут в папке `input/`. Их можно использовать:

```powershell
# Через MCP сервер
python tools/pdf_ai_ocr.py "input/sport_detailed.pdf" "output/sport.md" --model qwen4:latest

# Или через парсер
dotnet run --project src/PdfInsight.McpServer
```

## Зависимости

- Python 3.8+
- Pillow (PIL)
- pypdf (для комбинирования PDF)

```powershell
pip install Pillow pypdf
```
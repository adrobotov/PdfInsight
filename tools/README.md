# PdfInsight — вспомогательные утилиты

Скрипты в этой папке дополняют основной проект PdfInsight (.NET MCP-сервер).
Они нужны для альтернативных путей OCR и разовой обработки книг.

## Python-утилиты OCR

Альтернативный путь распознавания через **Ollama** vision-модель (в отличие от
основного проекта, который использует llama-server). Требуют установленный
`pdftoppm` (Poppler) и запущенный Ollama с vision-моделью.

| Скрипт | Назначение |
| --- | --- |
| `pdf_ai_ocr.py` | Постраничный OCR: рендер страниц PDF в PNG, отправка в Ollama vision-модель, сборка единого Markdown-файла. |
| `pdf_to_latex_ocr.py` | То же, но собирает единый LaTeX-документ с сохранением форматирования. |
| `fix_latex.py` | Постобработка LaTeX: исправление типичных ошибок из вывода AI OCR. |

Пример:

```bash
python tools/pdf_ai_ocr.py input.pdf output.md --model qwen4:latest --dpi 150 --concurrency 2
python tools/fix_latex.py output.tex
```

Переменная окружения `OLLAMA_URL` (по умолчанию `http://127.0.0.1:11434`) задаёт
адрес Ollama.

## Скрипты сборки и запуска

| Скрипт | Назначение |
| --- | --- |
| `build-llama-cuda.bat` | Сборка llama.cpp с поддержкой CUDA (Windows). |
| `start-vlm.bat` | Запуск llama-server с vision-моделью (Windows). |
| `extract-book.ps1` / `extract-book/` | Пайплайн извлечения книги через PdfInsight. |
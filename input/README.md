# Тестовые PDF-примеры

Коллекция тестовых PDF для проверки качества разбора PdfInsight и OCR. Все файлы
сгенерированы (см. раздел «Чем сгенерировано») и покрывают основные типы контента:
таблицы, математические формулы, химические структуры, диаграммы, многоколоночный
текст и реальные тексты из 9 предметных областей.

> **Важно: все PDF растровые.** Они собраны из PNG-изображений
> (`tools\generate_detailed_domains.py` рисует текст на bitmap,
> `tools\combine_to_pdf.py` вкладывает PNG в страницы), поэтому **текстового слоя
> нет**. В режиме `fast` у `parse_pdf` такие страницы классифицируются как `scanned`,
> а markdown возвращается пустым — это корректное поведение инструмента. Чтобы
> реально прочитать эти файлы, используйте режимы `hybrid` или `vlm` (рендер +
> VLM) либо `diff_engines`.

## Разбор примеров

Пакетные скрипты (подробности — в [scripts/README.md](../scripts/README.md)):

```powershell
# Все примеры: каждая страница читается только моделью (нужен VLM)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-input-batch.ps1 -Mode vlm

# Текстовый слой + VLM-починка сканов
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-input-batch.ps1 -Mode hybrid

# Сравнение текстового слоя и VLM постранично (similarity / verdict)
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\run-input-diff.ps1
```

Результаты пишутся в `output\input-batch\<mode>\` и `output\input-diff\`
(markdown на каждый файл + сводный `report.md`).

## Состав

### Детализированные тексты по сферам (9 файлов)

| Файл | Содержание |
|---|---|
| `sport_detailed.pdf` | Олимпийские игры, рекорды, тренировочный процесс, виды спорта |
| `tech_detailed.pdf` | Языки программирования, веб-разработка, AI, blockchain, DevOps |
| `science_detailed.pdf` | Физика, химия, биология, астрономия, математика, методология |
| `business_detailed.pdf` | Стартапы, маркетинг, финансы, менеджмент, e-commerce, экономика |
| `medical_detailed.pdf` | Диагностика, терапия, заболевания, фармация, документация |
| `legal_detailed.pdf` | Договоры, процесс, уголовное/корпоративное/налоговое/трудовое право |
| `education_detailed.pdf` | Высшее/онлайн образование, методика, технологии, стандарты |
| `social_media_detailed.pdf` | Платформы, контент, таргетинг, аналитика, SMM-стратегия |
| `tourism_detailed.pdf` | Визы, транспорт, проживание, типы туризма, бюджет, устойчивый туризм |

### Комплексные документы

| Файл | Описание |
|---|---|
| `all_domains_detailed.pdf` | Все 9 сфер в одном документе (объединение `*_detailed.pdf`) |
| `all_tests_combined.pdf` | Все типы контента в одном PDF (объединение `test_*.png`) |
| `test_life_activities.pdf` | Краткая версия со всеми сферами |
| `test_complex_mixed.pdf` | 6 страниц: таблица + математика + текст + химия + органика + биология |

### Специализированные типы контента

| Файл | Содержание |
|---|---|
| `test_tables.pdf` | Таблица данных (строки × колонки) |
| `test_text_formatting.pdf` | Жирный/курсив/подчёркнутый текст, списки |
| `test_math.pdf` | Математические формулы с Unicode суб/суперскриптами |
| `test_chemistry.pdf` | Химические формулы H₂O, CO₂, H₂SO₄ и типы реакций |
| `test_organic_structures.pdf` | Органика: алканы, алкены, алкины, арены, функциональные группы |
| `test_biology.pdf` | Биологические схемы (структура клетки) |
| `test_diagrams.pdf` | Блок-схемы алгоритма |
| `test_multicolumn.pdf` | Многоколоночный текст |
| `test_mixed.pdf` | Смешанный контент: таблица + формула + список + график |

### Исходные PNG (11 файлов)

`font_test_comparison.png`, `test_biology.png`, `test_chemistry.png`,
`test_diagram.png`, `test_formatted_text.png`, `test_life_activities.png`,
`test_math_formulas.png`, `test_mixed.png`, `test_multicolumn.png`,
`test_organic_structures.png`, `test_table.png` — исходные изображения, из которых
собраны PDF. `FONT_UNICODE_SUPPORT.md` описывает поддержку Unicode-индексов шрифтом
Segoe UI.

**Итого:** 22 PDF + 11 PNG.

## Чем сгенерировано

| Скрипт | Что создаёт |
|---|---|
| `tools\generate_test_images.py` | `test_*.png` (исходные изображения) |
| `tools\combine_to_pdf.py` | `test_*.pdf`, `all_tests_combined.pdf`, `test_complex_mixed.pdf` (из PNG) |
| `tools\generate_detailed_domains.py` | `*_detailed.pdf` (9 сфер, текст рисуется на bitmap) |
| `tools\combine_detailed_domains.py` | `all_domains_detailed.pdf` (объединение `*_detailed.pdf`) |

## Альтернативный OCR через Ollama

Помимо PdfInsight, над этими файлами можно прогнать альтернативные Python-утилиты
через Ollama vision-модель (`tools\pdf_ai_ocr.py`, `tools\pdf_to_latex_ocr.py`) —
подробности в [tools/README.md](../tools/README.md).
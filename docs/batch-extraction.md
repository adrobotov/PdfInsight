# Пакетное извлечение книг в Markdown

`tools/extract-book` — CLI, которое превращает целый PDF (книгу на сотни
страниц) в один Markdown-файл через запущенный `PdfInsight.McpWeb`. Два режима —
быстрый (текстовый слой) и медленный, ноточный (VLM с восстановлением формул).

## Когда какой режим

| | `--mode fast` | `--mode vlm` |
|---|---|---|
| Скорость | ~0.05 с/стр (675 стр за ~40 с) | ~40–100 с/стр (книга ≈ 7–18 ч) |
| Что читает | текстовый слой PDF (PdfPig) | картинку страницы (Qwen3-VL) |
| Формулы | **плоский текст**, структура теряется | **восстанавливаются** (модель отдаёт LaTeX/текст) |
| Нужен VLM | нет | да (llama-server с vision-моделью) |
| Нужен pdftoppm | нет | да (растеризация) |

Правило простое: **для связного текста хватает `fast`; для формул и сканов нужен
`vlm`.** Смешанный подход — извлечь книгу в `fast`, а проблемные страницы
перепроверить точечным `inspect_region`.

## Подготовка

1. Поднимите стек (нужен и VLM для `vlm`-режима):

   ```powershell
   docker compose -f docker/docker-compose.yml up -d
   ```

2. Сделайте PDF книги доступным контейнеру. Самый простой способ — примонтировать
   папку. Пересоздайте `mcp-web` с томом на удобную папку:

   ```powershell
   docker stop pdfinsight-mcp-web; docker rm pdfinsight-mcp-web
   docker run -d --name pdfinsight-mcp-web --network pdfinsight_default `
     -p 5198:8080 -v "${PWD}\output:/data" `
     -e PDFINSIGHT_Vlm__BaseUrl=http://llama-cpp:8080 `
     -e PDFINSIGHT_Rendering__PopplerPath=pdftoppm `
      -e PDFINSIGHT_FileAccess__Enabled=true `
      -e PDFINSIGHT_FileAccess__AllowedDirectories__0=/data `
     pdfinsight/mcp-web:local
   ```

   Положите книгу в `output\book.pdf` — она будет видна контейнеру как
   `/data/book.pdf`.

## Запуск

### Быстро (текстовый слой)

```powershell
dotnet run --project tools\extract-book -c Release -- `
  "output\book.pdf" "output\book.md" `
  --mode fast --server-path "/data/book.pdf"
```

### Медленно, с формулами (VLM)

```powershell
dotnet run --project tools\extract-book -c Release -- `
  "output\book.pdf" "output\book-vlm.md" `
  --mode vlm --server-path "/data/book.pdf"
```

VLM-режим пишет файл **после каждой страницы** (инкрементально), поэтому:

- прогресс виден в файле и в логе в реальном времени;
- процесс можно остановить и позже продолжить с нужной страницы (`--start`);
- файл всегда в валидном UTF-8, даже если прервать на середине.

## Флаги

| Флаг | По умолчанию | Что делает |
|---|---|---|
| `--mode` | `fast` | `fast` (текстовый слой) или `vlm` (Qwen3-VL) |
| `--endpoint` | `http://localhost:5198/mcp` | адрес MCP-сервера |
| `--server-path` | путь к PDF | путь к PDF **так, как его видит сервер** (в контейнере это `/data/...`) |
| `--start` / `--end` | 1 / конец | диапазон страниц (удобно для дозапуска и отладки) |
| `--dpi` | 150 (из конфига) | разрешение растра для VLM; формулы читаются лучше на 200 |
| `--instruction` | стандартный промпт | своя формулировка для VLM (только `vlm`) |
| `--batch` | 50 | страниц в одном запросе (только `fast`) |

## Почему хост-путь и сервер-путь разные

Экстрактор крутится на хосте и проверяет `File.Exists` по **хостовому** пути,
а файл для MCP-сервера лежит в **его** файловой системе (контейнер = `/data/...`).
Поэтому хост-путь передаётся как аргумент, а `--server-path` — то, что увидит
сервер. Без тома (сервер на хосте) оба совпадают и `--server-path` не нужен.

## Проверка результата

Результат — UTF-8 без BOM с маркерами `<!-- page N -->` между страницами.
Кириллица корректна, если читать файл как UTF-8 (консоль PowerShell 5.1 по
умолчанию её портит — это ограничение консоли, не файла).

# PdfInsight — документация

MCP-сервер, который разбирает PDF и **сам сообщает, чему из своего текста не
доверяет**. Обычная обёртка над парсером отдаёт текст как факт; PdfInsight отдаёт
текст вместе с картой уверенности по блокам, чтобы агент точечно перепроверил
проблемные места, а не глотал 300 страниц целиком.

## Навигация

| Документ | О чём |
|---|---|
| [architecture.md](architecture.md) | Из чего состоит решение: проекты, слои, поток данных |
| [deployment-local.md](deployment-local.md) | Развёртывание на одной машине: stdio, web, нативный VLM |
| [deployment-network.md](deployment-network.md) | Сетевое и контейнерное развёртывание (Docker Compose, GPU) |
| [configuration.md](configuration.md) | Все параметры `appsettings.json` и переменные окружения |
| [using-services.md](using-services.md) | Подключение клиентов и работа с четырьмя инструментами |
| [batch-extraction.md](batch-extraction.md) | Пакетное извлечение книг в Markdown (`tools/extract-book`) |
| [../scripts/README.md](../scripts/README.md) | Пакетные скрипты: разбор примеров в `input/`, сравнение движков, оркестрация книги |
| [operations.md](operations.md) | Эксплуатация: health, метрики, алерты, runbook инцидентов |
| [../SECURITY.md](../SECURITY.md) | Threat model и сообщение об уязвимостях |
| [../CONTRIBUTING.md](../CONTRIBUTING.md) | Участие в разработке, сборка и тесты |

## Четыре инструмента

| Инструмент | Что делает | Нужен VLM |
|---|---|---|
| `parse_pdf` | Текстовый слой, классификация страниц, скоринг блоков, `low_confidence_blocks` | нет (`fast`); да (`hybrid`, `vlm`) |
| `inspect_region` | Рендерит область страницы и читает её через VLM | да |
| `diff_engines` | Сравнивает текстовый слой и VLM постранично, даёт `similarity` и `verdict` | да |
| `get_document_structure` | Закладки (outline), ссылки, аннотации и изображения документа | нет |

## Два транспорта

Один и тот же набор инструментов доступен двумя способами:

- **stdio** (`PdfInsight.McpServer`) — для локального клиента на той же машине;
- **HTTP / streamable MCP** (`PdfInsight.McpWeb`) — для удалённого доступа и
  нескольких клиентов по сети.

Логика не дублируется: `McpWeb` ссылается на сборку `McpServer` и подключает её
инструменты. Подробно — в [architecture.md](architecture.md).

> HTTP-транспорт (`McpWeb`) может быть защищён bearer-токеном, CORS и
> HTTPS-редиректом (секция `Security`, по умолчанию выключено), а доступ к PDF
> ограничен политикой `FileAccess` (пустой `AllowedDirectories` при
> `Enabled=true` запрещает чтение всех файлов). Подробно — в
> [configuration.md](configuration.md) и [deployment-network.md](deployment-network.md).

## Быстрый выбор сценария

- **Один локальный клиент (VS Code / Claude Code / Cursor)** → stdio,
  [deployment-local.md](deployment-local.md#stdio).
- **Несколько клиентов или доступ по сети** → HTTP или Docker,
  [deployment-network.md](deployment-network.md).
- **Точная настройка порогов и модели** → [configuration.md](configuration.md).

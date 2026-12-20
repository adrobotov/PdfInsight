# Сетевое и контейнерное развёртывание

Полный стек в Docker поднимается одной командой. Два контейнера: `llama-cpp`
(vision-модель) и `mcp-web` (HTTP-транспорт MCP), связанные внутренней сетью
Compose.

## Docker Compose

### Что поднимается

| Сервис | Образ | Порт на хосте | Назначение |
|---|---|---|---|
| `llama-cpp` | `ghcr.io/ggml-org/llama.cpp:server` | `8081` → 8080 | Qwen3-VL-4B: разбор сканов и низкоеуверенных блоков |
| `mcp-web` | собирается из `docker/Dockerfile.web` | `5198` → 8080 | MCP по HTTP на `/mcp` |

Модель (~2.3 ГБ + 432 МБ mmproj) **не зашивается в образ** — монтируется томом
из папки на хосте (`MODELS_DIR`), так что пересборка образа не тянет веса.

### Шаг 1. Путь к модели

Скопируйте пример и укажите, где лежат GGUF-файлы:

```powershell
Copy-Item docker\.env.example docker\.env
notepad docker\.env   # MODELS_DIR=D:\Models\Qwen3-VL-4B
```

Ожидается, что в `MODELS_DIR` лежат:

- `Qwen3VL-4B-Instruct-Q4_K_M.gguf`
- `mmproj-Qwen3VL-4B-Instruct-Q8_0.gguf`

Модель скачана с
[Qwen/Qwen3-VL-4B-Instruct-GGUF](https://huggingface.co/Qwen/Qwen3-VL-4B-Instruct-GGUF).

### Шаг 2. GPU (необязательно)

Для GPU (RTX 5060 Ti и новее) нужен установленный `nvidia-container-toolkit`.
Блок `deploy.resources.reservations.devices` в `docker-compose.yml` резервирует
все GPU для `llama-cpp`.

**На CPU**: уберите блок `deploy:` из сервиса `llama-cpp` и замените `-ngl 99`
на `-ngl 0` в его `command`.

### Шаг 3. Запуск

```powershell
docker compose -f docker/docker-compose.yml up --build
```

Первый запуск скачивает базовый образ llama.cpp и собирает `mcp-web`. Готово,
когда `llama-cpp` проходит healthcheck и `mcp-web` стартует (он ждёт
`service_healthy` от `llama-cpp`).

Проверка:

```powershell
curl http://localhost:8081/health          # VLM готов
# MCP-эндпоинт: http://localhost:5198/mcp
```

### Остановка

```powershell
docker compose -f docker/docker-compose.yml down
```

Данные модели не теряются — она монтируется с хоста, а не хранится в контейнере.

## Как контейнеры находят друг друга

Внутри сети Compose сервис доступен по имени. `mcp-web` указывает на VLM так:

```yaml
environment:
  PDFINSIGHT_Vlm__BaseUrl: http://llama-cpp:8080
```

Это перекрывает `Vlm:BaseUrl` из `appsettings.json` (где для локальной разработки
зашит `http://192.168.0.22:8080`). Механизм переопределения —
`AddEnvironmentVariables("PDFINSIGHT_")` в `Program.cs`; подробнее в
[configuration.md](configuration.md).

## Доступ по сети (с других машин)

По умолчанию порты публикуются на `localhost`. Чтобы открыть доступ извне:

1. На хосте с Docker разрешите входящие подключения к портам `5198` (MCP) и
   при необходимости `8081` (VLM health/API).
2. Клиенты подключаются к `http://<хост>:5198/mcp`.

> MCP-транспорт по HTTP не аутентифицируется сам по себе. Не выставляйте порт
> `5198` напрямую в интернет — поставьте перед ним reverse-proxy с TLS и
> авторизацией (например, Caddy/nginx или OAuth-прокси для MCP).

## Сборка образа отдельно

Если нужен только web-образ без VLM (например, VLM поднимается где-то ещё):

```powershell
docker build -f docker/Dockerfile.web -t pdfinsight/mcp-web:local .
docker run --rm -p 5198:8080 `
  -e PDFINSIGHT_Vlm__BaseUrl=http://host.docker.internal:8080 `
  pdfinsight/mcp-web:local
```

`host.docker.internal` позволяет контейнеру достучаться до VLM на хосте.

## Ресурсы и производительность

- `llama-cpp`: `-c 8192` — контекст 8K токенов. Полная страница при 150 DPI ≈ 2100
  prompt-токенов; на RTX 5060 Ti (16 ГБ) Q4_K_M 4B помещается с запасом.
- `Pipeline:MaxParallelVlm = 2` — на GPU можно поднять, на CPU inference упрётся
  в ядра.
- Для документа на 100 страниц в `hybrid` закладывайте ~час; точечный
  `inspect_region` почти всегда выгоднее сплошного `hybrid`.

# Сетевое и контейнерное развёртывание

Полный стек в Docker поднимается одной командой. Два контейнера: `llama-cpp`
(vision-модель) и `mcp-web` (HTTP-транспорт MCP), связанные внутренней сетью
Compose.

## Docker Compose

### Что поднимается

| Сервис | Образ | Порт на хосте | Назначение |
|---|---|---|---|
| `llama-cpp` | `ghcr.io/ggml-org/llama.cpp:server` | не публикуется (внутренний `8080`) | Qwen3-VL-4B: разбор сканов и низкоеуверенных блоков |
| `mcp-web` | собирается из `docker/Dockerfile.web` | `5198` → 8080 | MCP по HTTP на `/mcp` |

Модель (~2.3 ГБ + 432 МБ mmproj) **не зашивается в образ** — монтируется томом
из папки на хосте (`MODELS_DIR`), так что пересборка образа не тянет веса.

> Порт llama.cpp (`8080`) **наружу не публикуется**: `mcp-web` ходит к нему по
> имени сервиса `llama-cpp` внутри сети Compose. Если нужен прямой доступ к VLM
> с хоста или других машин, раскомментируйте блок `ports` у сервиса `llama-cpp`
> в `docker-compose.yml` (лучше bind к `127.0.0.1` или за reverse-proxy).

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
# llama не публикуется наружу — готовность VLM смотрим изнутри контейнера:
docker exec pdfinsight-llama curl -fsS http://localhost:8080/health
docker compose -f docker/docker-compose.yml ps      # health обоих сервисов
# Liveness (процесс жив) и readiness (VLM + Poppler) веб-хоста:
curl http://localhost:5198/health/live
curl http://localhost:5198/health/ready
# MCP-эндпоинт: http://localhost:5198/mcp
```

### Шаг 4. Папка с PDF (доступ к файлам)

По умолчанию `FileAccess:Enabled=true` и пустой `AllowedDirectories` запрещают
чтение **всех** файлов (fail-safe), поэтому `parse_pdf` вернул бы `Access denied`.
В `docker-compose.yml` разрешённый корень уже задан: папка `docker/pdfs` на хосте
(путь настраивается через `PDFINSIGHT_PDF_DIR`) монтируется в контейнер как
`/data/pdfs` (read-only) и становится единственной разрешённой директорией.

Кладите разбираемые PDF в `docker/pdfs` (или укажите свою папку через
`PDFINSIGHT_PDF_DIR`) и передавайте инструмента путь `/data/pdfs/<файл>.pdf`.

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

Это перекрывает `Vlm:BaseUrl` из `appsettings.json` (где дефолт —
`http://127.0.0.1:8080`). Механизм переопределения —
`AddEnvironmentVariables("PDFINSIGHT_")` в `Program.cs`; подробнее в
[configuration.md](configuration.md).

## Доступ по сети (с других машин)

По умолчанию порт MCP публикуется на `localhost:5198`. Чтобы открыть доступ извне:

1. На хосте с Docker разрешите входящие подключения к порту `5198` (MCP).
   Порт llama.cpp наружу не публикуется (он доступен только внутри compose-сети);
   если нужен прямой доступ к VLM с других машин, раскомментируйте блок `ports`
   у сервиса `llama-cpp` и ограничьте его reverse-proxy.
2. Клиенты подключаются к `http://<хост>:5198/mcp`.

### Безопасность веб-версии

У `McpWeb` есть встроенные opt-in настройки (секция `Security`; подробнее в
[configuration.md](configuration.md)). По умолчанию всё выключено — для локальной
разработки это безопасно, но **для доступа по сети включите как минимум токен**:

| Ключ (env) | По умолчанию | Что делает |
|---|---|---|
| `Security:ApiKey` (`PDFINSIGHT_Security__ApiKey`) | пусто | Bearer-токен на `/mcp`. Задайте длинный случайный секрет; клиент шлёт `Authorization: Bearer <токен>` |
| `Security:RequireApiKey` (`PDFINSIGHT_Security__RequireApiKey`) | `false` | При `true` контейнер не стартует в `Production` без `ApiKey` (fail-fast) |
| `Security:AllowedCorsOrigins` (`PDFINSIGHT_Security__AllowedCorsOrigins__0`) | пусто | Разрешённые Origin для браузерных клиентов (CORS) |
| `Security:RequireHttps` (`PDFINSIGHT_Security__RequireHttps`) | `false` | HTTPS-редирект (307); включайте только при терминации TLS |

Health-эндпоинты (`/health/live`, `/health/ready` и алиас `/health`) не
перекрываются токеном — их опрашивают Docker healthcheck и балансировщики.
`/health/live` всегда отвечает `200`, пока жив процесс; `/health/ready` возвращает
`503`, если VLM или Poppler недоступны. Сравнение токена выполняет за постоянное
время (`CryptographicOperations.FixedTimeEquals`), поэтому секрет не «утекает» по
времени ответа.

> MCP-транспорт по HTTP сам по себе не аутентифицируется. Встроенный bearer-токен
> закрывает базовый случай; для публичного доступа всё равно поставьте перед `5198`
> reverse-proxy с TLS (Caddy/nginx) или OAuth-прокси для MCP.

## Сборка образа отдельно

Если нужен только web-образ без VLM (например, VLM поднимается где-то ещё):

```powershell
docker build -f docker/Dockerfile.web -t pdfinsight/mcp-web:local .
docker run --rm -p 5198:8080 `
  -e PDFINSIGHT_Vlm__BaseUrl=http://host.docker.internal:8080 `
  -e PDFINSIGHT_FileAccess__Enabled=true `
  -e PDFINSIGHT_FileAccess__AllowedDirectories__0=/data/pdfs `
  -v <путь-к-папке-с-pdf>:/data/pdfs:ro `
  pdfinsight/mcp-web:local
```

`host.docker.internal` позволяет контейнеру достучаться до VLM на хосте. Без
`PDFINSIGHT_FileAccess__AllowedDirectories__0` политика доступа запрещает чтение
всех файлов и `parse_pdf` вернёт `Access denied` — укажите абсолютный путь к
папке с PDF и примонтируйте её в `/data/pdfs`.

## Ресурсы и производительность

- `llama-cpp`: `-c 8192` — контекст 8K токенов. Полная страница при 150 DPI ≈ 2100
  prompt-токенов; на RTX 5060 Ti (16 ГБ) Q4_K_M 4B помещается с запасом.
- `Pipeline:MaxParallelVlm = 2` — на GPU можно поднять, на CPU inference упрётся
  в ядра.
- Для документа на 100 страниц в `hybrid` закладывайте ~час; точечный
  `inspect_region` почти всегда выгоднее сплошного `hybrid`.

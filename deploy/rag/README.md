# Развёртывание RAG в локальном стенде

Сервис `rag` реализован на .NET (`rag/GeoContext.Rag`) и предоставляет внутренний HTTP-контракт `/v1`
([openapi.yaml](../../contracts/rag.openapi.yaml)). В локальном стенде он запускается профилем `rag` корневого
`compose.yaml` вместе с Qdrant:

- `rag` и `qdrant` не публикуют порты на хост и подключены к сети `cybercore-local-net` (внешняя сеть локального стенда `cybercore-local-net`);
- `geocontext` входит в ту же сеть и обращается к RAG по `http://rag:8000`;
- шлюз Caddy не имеет маршрутов к `rag`, Qdrant, Ollama и реранкеру;
- `rag-relay` (Caddy, файл `relay.Caddyfile`) входит в `cybercore-local-net` и через `host.docker.internal` (extra_hosts `host.docker.internal:host-gateway`) пропускает только фиксированные пути к Ollama (`/api/embed`, `/api/chat`, `/api/tags`), реранкеру (`/rerank`, `/v1/rerank`, `/health`) и внешнему OpenAI-совместимому API на `:11435` (`/v1/chat/completions`, `/v1/models`); RAG обращается к нему как `http://rag-relay:11434`, `http://rag-relay:8081` и `http://rag-relay:11435/v1`;
- том оригиналов `database` монтируется в `rag` только для чтения как `/originals` (оригиналы лежат в `/originals/documents/<sha256>`);
- секрет scope-токена передаётся файлом (bind-mount `/run/secrets/rag_scope_secret`), в репозитории только `scope_secret.example`.

## Запуск

```powershell
# 1. Сгенерировать локальный секрет (вне Git, например в ../cybercore-agents/.local)
$dir = '.local'
New-Item -ItemType Directory -Force $dir | Out-Null
$secret = Join-Path $dir 'rag_scope_secret'
if (!(Test-Path $secret)) {
  [IO.File]::WriteAllText((Join-Path (Resolve-Path $dir) 'rag_scope_secret'),
    [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)))
}
$env:RAG_SCOPE_SECRET_FILE = $secret
$env:RAG_ENABLED = 'true'

# 2. Поднять стенд с профилем rag и собрать приложение и сервис RAG
docker compose --profile rag up -d --build --wait geocontext rag qdrant
```

Без профиля `rag` приложение работает как раньше: `Rag__Enabled=false`, поиск по объектам, ручные
исследования и вход не зависят от RAG; кнопки документов сообщают, что смысловой поиск выключен.

## Минимальный RAG на публичном узле

`deploy/production/compose.yaml` поднимает `rag` с `rag.config.minimal.json` (только генерация по явным источникам, без Qdrant) и `rag-relay` в сетях `geocontext-prod-rag-net` (внутренняя) и `geocontext-prod-rag-egress`. Порты не публикуются. В `deploy/production/.env` задаются `RAG_ENABLED=true`, `RAG_IMAGE`, `RAG_SCOPE_SECRET_FILE=.local/rag_scope_secret` и `RAG_OLLAMA_UPSTREAM=host.docker.internal:21434`; секрет создаётся вне Git (32 случайных байта в hex). Ollama для Vulkan запускается на loopback-порту 21434 скриптом `scripts/rag/31-ollama-vulkan-server.ps1` (или заданием планировщика при входе). Модель и параметры: `qwen2.5:7b-instruct`, режим `minimal`, см. [ADR 0037](../../docs/adr/0037-minimal-rag-production.md).

## Связка с нативными Ollama и реранкером

Ollama (`127.0.0.1:11434`) и реранкер `llama-server` (`127.0.0.1:8081`) слушают только loopback.
Контейнер `rag-relay` (профиль `rag`) проксирует к ним только фиксированные пути и подставляет
`Host: 127.0.0.1:11434` для Ollama. На Docker Desktop это обходит недоступность хоста из сети
контейнеров без открытия портов Ollama в локальную сеть; сам RAG портов не публикует. Адреса upstream можно переопределить переменными
`RAG_OLLAMA_UPSTREAM` и `RAG_RERANKER_UPSTREAM` (по умолчанию `host.docker.internal:11434` и
`:8081`). Адрес внешнего OpenAI-совместимого API задаётся `RAG_OPENAI_UPSTREAM` (по умолчанию
`api.openai.com`); запросы к нему идут только через `rag-relay:11435`, а API-ключ вводится в
личном кабинете, шифруется в `geo.db` и не хранится в файлах конфигурации. Скрипт-заготовка
`scripts/rag/30-host-relay.ps1` для relay на хосте не нужен, если
используется контейнер `rag-relay`. Нативный режим разработки:

- RAG: `dotnet run --project rag/GeoContext.Rag -- --config rag/rag.config.example.json` с `providers.mode=fake` или `real` и loopback-адресами Ollama/Qdrant;
- Qdrant для разработки: `scripts/rag/20-qdrant-start.ps1` (порт только `127.0.0.1:6333`);
- `scripts/rag/10-reranker-start.ps1` (или `-CpuOnly` для режимов `quality`/`russian`).

## Ресурсы и тома

| Том | Назначение | В бэкапе |
|---|---|---|
| `database` (`geocontext`) | `geo.db`, оригиналы `/data/documents` | обязательно |
| `keys`, `audit` | ключи и аудит приложения | обязательно |
| `rag-data` | очередь SQLite, журналы JSONL без текстов | по желанию |
| `rag-qdrant-data` | коллекции Qdrant | по желанию (снапшот) или пересборка из оригиналов |

Восстановление после потери `rag-data` и `rag-qdrant-data`: оригиналы остаются в `database`, владелец
нажимает «Повторить индексацию» у документов (или переиндексирует папку «Материалы → Документы»).
После прерывания индексации задания в SQLite возвращаются в очередь, точки пишутся идемпотентно
(UUIDv5 от адреса версии и номера чанка).

## Ограничения извлечения

TXT, MD, HTML и DOCX извлекаются встроенными средствами. Для PDF используется минимальный
парсер простых текстовых PDF без новых зависимостей; сканы, OCR и сложная вёрстка требуют
внешнего извлечения (например, `pdftotext`/OCR), что отмечено в CHANGELOG как непроверенный сценарий.

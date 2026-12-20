# Развёртывание RAG в локальном стенде

Сервис `rag` реализован на .NET (`rag/GeoContext.Rag`) и предоставляет внутренний HTTP-контракт `/v1`
([openapi.yaml](../../rag/openapi.yaml)). В локальном стенде он запускается профилем `rag` корневого
`compose.yaml` вместе с Qdrant:

- `rag` и `qdrant` не публикуют порты на хост и подключены только к внутренней сети `cybercore-rag-net`;
- `geocontext` входит в `cybercore-apps-net` и `cybercore-rag-net`, обращается к RAG по `http://rag:8000`;
- шлюз Caddy не имеет маршрутов к `rag`, Qdrant, Ollama и реранкеру;
- том оригиналов `database` монтируется в `rag` только для чтения как `/originals` (оригиналы лежат в `/originals/documents/<sha256>`);
- секрет scope-токена передаётся файлом (bind-mount `/run/secrets/rag_scope_secret`), в репозитории только `scope_secret.example`.

## Запуск

```powershell
# 1. Сгенерировать локальный секрет (вне Git, например в ../cybercore-agents/.local)
$dir = '..\cybercore-agents\.local'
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

## Связка с нативными Ollama и реранкером

Ollama (`127.0.0.1:11434`) и реранкер `llama-server` (`127.0.0.1:8081`) слушают только loopback.
Выбранный вариант — **host-relay**: небольшой relay на интерфейсе, видимом Docker, проксирует
только два эндпоинта на loopback, правило брандмауэра Windows разрешает входящие только из подсети
Docker. Ollama и реранкер остаются на `127.0.0.1`, из локальной сети порты недоступны.
Конфигурация контейнера ожидает их как `host.docker.internal:11434` и `host.docker.internal:8081`.

Скрипт-заготовка relay и правило брандмауэра: `scripts/rag/30-host-relay.ps1` (запуск от администратора
для правила брандмауэра). **На этом ПК сетевой путь контейнер → Ollama/реранкер в рамках текущей
сессии не проверялся** (Docker и Ollama не запущены); до проверки используйте нативный режим разработки:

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

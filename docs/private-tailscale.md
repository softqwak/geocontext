# Приватный доступ через Tailscale

Полный Геоконтекст вместе с RAG можно открыть только для своих устройств в сети Tailscale, не
публикуя локальный стенд в интернет. Решение и границы доверия описаны в
[ADR 0014](adr/0014-private-tailscale.md). Публичная поставка для интернета по-прежнему
[отдельная информационная страница](production.md).

## Что понадобится

- Docker Desktop с Linux-контейнерами, запущенный Ollama (`127.0.0.1:11434`) и реранкер
  (`127.0.0.1:8081`, скрипт `scripts/rag/10-reranker-start.ps1`).
- Tailscale на ПК и на устройствах, с которых нужен доступ. В админ-консоли Tailscale один раз
  включите **Serve** для узла (Tailscale выдаст ссылку `https://login.tailscale.com/f/serve?...`).
- Funnel включать не нужно: `tailscale serve` публикует адреса только внутри вашего tailnet.

Узнайте полное имя узла: `tailscale status --json` → `Self.DNSName` (например,
`desktop-xxxx.tailXXXX.ts.net`). Ниже оно обозначено как `<узел>`.

## Настройка

1. Создайте рабочие копии `../cybercore-gateway` и `../cybercore-agents` по инструкции из
   [README](../README.md) и выполните первичную инициализацию.
2. В каталоге `cybercore-agents` создайте `.local/rag_scope_secret` (64 hex-символа) и `.env`:

   ```text
   AGENT1_BASE_URL=https://<узел>:8443
   AGENT2_BASE_URL=https://agent2.localhost
   ```

3. В корне GeoContext создайте `.env` (он исключён из Git):

   ```text
   RAG_ENABLED=true
   RAG_SCOPE_SECRET_FILE=C:/Users/<пользователь>/Documents/cybercore/cybercore-agents/.local/rag_scope_secret
   GEO_ALLOWED_HOSTS=geocontext.localhost;localhost;<узел>
   GEO_LOCAL_ORIGIN=https://<узел>
   GEO_PRIVATE_NETWORK=true
   GEO_AGENT1_NAME=Север
   GEO_AGENT1_URL=https://<узел>:8443
   GEO_AGENT2_NAME=Вега
   GEO_AGENT2_URL=https://agent2.localhost
   ```

4. Поднимите стек с профилем `rag` (или `scripts/start-local.ps1 -WithRag`):

   ```powershell
   docker compose --profile rag up -d --build --wait --wait-timeout 300 geocontext rag rag-relay qdrant
   ```

   Если на только что созданных томах `geocontext` завершился ошибкой SQLite
   `unable to open database file`, подождите несколько секунд и повторите `up` без `--build`:
   том инициализируется один раз.

5. Опубликуйте loopback-порты шлюза в tailnet:

   ```powershell
   tailscale serve --bg --https=443 http://127.0.0.1:18080
   tailscale serve --bg --https=8443 http://127.0.0.1:18081
   tailscale serve --bg --http=80 http://127.0.0.1:18083
   tailscale serve status
   ```

   Порт 80 перенаправляет на HTTPS (loopback-слушатель Caddy `:18083`), чтобы адрес
   открывался и без явной схемы `https://`.

   На Windows Tailscale Serve занимает порты 80/443 на Tailscale-адресах, и Docker Desktop
   не может одновременно опубликовать их на `127.0.0.1` (ошибка `bind: address already in use`,
   из-за которой движок может остановиться). В рабочей копии `../cybercore-gateway/compose.yaml`
   удалите пробросы `127.0.0.1:80:80` и `127.0.0.1:443:443`, оставив только `18080–18083`;
   локальные адреса `*.localhost` при этом перестанут открываться, но доступ через `*.ts.net`
   продолжит работать. После правки пересоздайте шлюз:
   `docker compose up -d --force-recreate gateway`.

6. Откройте с телефона или другого устройства tailnet `https://<узел>` и войдите через агента
   «Север» (`https://<узел>:8443`). Пароль агента-1 лежит в
   `cybercore-agents/.local/agent1.txt`. Второй агент остаётся локальным
   (`https://agent2.localhost`), чтобы сессии не смешивались на одном имени хоста.

## Обслуживание

- Проверка состояния: `docker compose --profile rag ps`, `curl.exe https://<узел>/health`,
  `tailscale serve status`.
- RAG health доступен только изнутри: `docker compose --profile rag exec rag ... /v1/health`
  должен показывать `ollama: true`, `reranker: true`, `qdrant: true`.
- Отключить внешний доступ, не останавливая стек:
  `tailscale serve --https=443 off` и `tailscale serve --https=8443 off`.
- `rag-relay` — единственный контейнер, который может обращаться к Ollama и реранкеру на хосте; он
  пропускает только `/api/embed`, `/api/chat`, `/api/tags` и `/rerank`, `/v1/rerank`, `/health`.
  RAG, Qdrant и relay не публикуют порты на хост.
- После перезагрузки ПК нужны Docker Desktop, Ollama, реранкер (ярлык в автозагрузке или
  `scripts/rag/10-reranker-start.ps1`) и Tailscale. Конфигурация `tailscale serve` сохраняется.

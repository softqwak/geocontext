# Локальный шлюз Геоконтекста

Сервис `gateway` в корневом Compose подключает [Caddyfile](Caddyfile) напрямую. Запускайте стенд из корня репозитория по [инструкции](../docs/local-setup.md). После изменения конфигурации пересоздайте шлюз из того же каталога командой `docker compose up -d --force-recreate gateway`. Том `cybercore-gateway-tls` хранит ключи и сертификаты.

| Адрес | Что обслуживает шлюз |
| --- | --- |
| `geocontext.localhost` | Кабинет. Запросы к `/api/*`, `/health` и `/auth/start` передаются серверу |
| `docs.geocontext.localhost` | Сайт документации при включённом профиле `docs` |
| `127.0.0.1:18080` | Приложение за Tailscale Serve |
| `127.0.0.1:18083` | Перенаправление HTTP на HTTPS для Tailscale Serve |

Клиент обращается к RAG через API приложения. У сервисов индексации и моделей нет публичных маршрутов. См. [частный доступ](../docs/private-tailscale.md), [правила трафика](../docs/adr/0010-rag-edge.md) и [конфигурацию публичного узла](../docs/production.md).

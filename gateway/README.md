# Локальный шлюз Cybercore

Исходная конфигурация обратного прокси для локального стенда: Caddy завершает TLS с локальным центром сертификации и маршрутизирует HTTPS-запросы к Геоконтексту, сайту документации и двум тестовым агентам.

Каталог `gateway/` — единственный источник истины. Рабочая копия создаётся рядом с проектом при первой установке:

```powershell
Copy-Item gateway ../cybercore-gateway -Recurse
& { Push-Location ../cybercore-gateway; try { ./start.ps1 -Initialize } finally { Pop-Location } }
```

Дальше шлюз запускается и останавливается в каталоге `../cybercore-gateway` командами `./start.ps1` и `docker compose up -d --force-recreate gateway` (последняя — после изменения `Caddyfile`). Скрипты `scripts/start-local.ps1`, `scripts/diagnose.ps1` и `scripts/smoke.py` ожидают рабочую копию именно там.

## Обновление

1. Внесите изменение в `gateway/Caddyfile` или `gateway/compose.yaml` и проверьте его в репозитории.
2. Перенесите изменённые файлы в `../cybercore-gateway` (не перезаписывая `.local` с ключами и сертификатами).
3. Пересоздайте контейнер: `docker compose up -d --force-recreate gateway`.
4. Проверьте адреса `https://geocontext.localhost`, `https://docs.geocontext.localhost`, `https://agent1.localhost`, `https://agent2.localhost`.

## Маршруты

| Адрес | Назначение |
|---|---|
| `geocontext.localhost` | Учебное демо GeoContext-Frontend; `/api/*`, `/health` и `/auth/start` — к приложению |
| `docs.geocontext.localhost` | Сайт документации |
| `agent1.localhost`, `agent2.localhost` | Тестовые агенты |
| `127.0.0.1:18080` | Кабинет и приложение для приватного контура Tailscale Serve (TLS завершает Tailscale) |
| `127.0.0.1:18081`, `127.0.0.1:18082` | Агенты для приватного контура Tailscale Serve |
| `127.0.0.1:18083` | Редирект HTTP→HTTPS для `tailscale serve --http=80` |

Дополнительные порты `18080–18083` слушают только loopback и не публикуются в сеть. Наружу в
tailnet их отдаёт `tailscale serve` (без Funnel); см. [приватный доступ](../docs/private-tailscale.md)
и [ADR 0014](../docs/adr/0014-private-tailscale.md). Сервис RAG, Qdrant, Ollama, реранкер и
`rag-relay` не маршрутизируются шлюзом и не публикуют порты. Правила фильтрации трафика и сетевой
сегментации описаны в [ADR 0010](../docs/adr/0010-rag-edge.md). Публичная поставка использует
собственный Caddy в `deploy/production/caddy` и от этого каталога не зависит.

Тома и сети проекта создаются с внешними именами `cybercore-gateway-tls`, `cybercore-apps-net`, `cybercore-agents-net`; их создаёт `start.ps1 -Initialize` или `scripts/ensure-network.ps1`.

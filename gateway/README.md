# Локальный шлюз тестового Geocontext

Этот каталог содержит `Caddyfile` для контейнера `geocontext-local-gateway`
(проект `geocontext-local`, сервис `gateway` в корневом `compose.yaml`).

- Слушает только loopback: `127.0.0.1:9443`.
- Адреса: `https://geocontext.localhost:9443` и `https://docs.geocontext.localhost:9443`.
- TLS — внутренний CA Caddy; корневой сертификат экспортируется в `.local/root.crt`
  командой `scripts/start-local.ps1`.
- Маршруты: `/api/*`, `/health`, `/auth/start` → `geocontext-local-api:8080`,
  остальное → `geocontext-local-frontend:8080`, документация → `geocontext-local-docs:8080`.
- RAG, Qdrant, Ollama и relay наружу не публикуются.

Публичный шлюз живёт отдельно в `../cybercore-gateway` и обслуживает только
production-Geocontext и хаб (`qwak.space`). Этот локальный шлюз от него не зависит.

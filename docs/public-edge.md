# Публичный доступ без Tailscale: IPv4 + Caddy HTTPS + Basic Auth

Экспериментальный вариант в ветке `feature/public-edge-auth` ([ADR 0015](adr/0015-public-edge-auth.md)).
Он открывает **полный** Геоконтекст с RAG и агентом входа в интернет по публичному IPv4, закрывая
шлюз Caddy обязательным **Basic Auth** и HTTPS с сертификатом Let's Encrypt для IP.

> **Важно.** Это отступление от [SECURITY.md](../SECURITY.md): протокол входа `VIEWER-ASSERTION/1`
> не предназначен для интернета. Защита держится на HTTPS, Basic Auth на шлюзе и пароле агента.
> Включайте режим осознанно; пароль Basic Auth и `.local` не публикуйте. Штатный способ публикации
> в интернет по-прежнему — только информационная страница `deploy/production`.

## Что нужно

- Docker Desktop с Linux-контейнерами, Python 3.11+.
- Запущенный проект агентов `../cybercore-agents` (нужен контейнер `agent-1`; его сеть
  `cybercore-agents-net` используется шлюзом). Данные и DID агента сохраняются.
- Публичный IPv4 (у SkyNet `188.243.70.72` динамический — при смене нужен новый сертификат и
  обновление `PUBLIC_HOST`) и доступ к роутеру для проброса портов.
- Отключённый Tailscale Serve: на Windows он занимает порты 80/443 и мешает Docker Desktop:
  `tailscale serve reset`.

## Настройка

1. Скопируйте `deploy/public-edge/.env.example` в `deploy/public-edge/.env` и укажите:

   ```text
   PUBLIC_HOST=188.243.70.72      # внешний IPv4
   BIND_IP=192.168.31.199         # LAN-адрес ПК
   AGENT_PORT=8443                # внешний порт агента
   ACME_EMAIL=you@example.org     # контакт Let's Encrypt
   BASIC_AUTH_USER=admin
   ```

2. На роутере (`http://192.168.31.1`) пробросьте TCP **80, 443, 8443** на `BIND_IP` (те же порты).
   Закрепите LAN-адрес ПК в DHCP. Не открывайте порты RAG, Qdrant, Ollama (11434) и реранкер (8081).
   В брандмауэре Windows при необходимости разрешите входящие 80/443/8443 (от администратора):

   ```powershell
   New-NetFirewallRule -DisplayName 'GeoContext public-edge 80/443/8443' -Direction Inbound `
     -Protocol TCP -LocalPort 80,443,8443 -Action Allow -Profile Private
   ```

3. Отключите Tailscale Serve (Tailscale можно оставить установленным):
   `tailscale serve reset`. Если локальный шлюз `cybercore-gateway` запущен и занимает порты —
   остановите его: `docker compose down` в `../cybercore-gateway`.

4. Из корня репозитория выполните:

   ```powershell
   python deploy/public-edge/manage.py auth     # создаст пароль в .local/edge_password.txt
   python deploy/public-edge/manage.py config   # проверит .env и compose
   python deploy/public-edge/manage.py stage    # пробная HTTP-01 выдача (нужен проброс порта 80)
   python deploy/public-edge/manage.py up       # рабочий сертификат и запуск всего стека
   ```

   `auth` печатает путь к файлу с паролем Basic Auth
   (`deploy/public-edge/.local/edge_password.txt`). Хеш хранится в
   `.local/basic-auth.caddy`, оба файла исключены из Git. Сменить пароль: `manage.py auth --rotate`,
   затем `manage.py up` (или пересоздать `edge`).

5. Откройте в браузере `https://188.243.70.72`:
   - браузер запросит Basic Auth: пользователь `admin`, пароль из
     `deploy/public-edge/.local/edge_password.txt`;
   - на странице входа выберите агента «Север» (`https://188.243.70.72:8443`);
   - на порту `8443` браузер снова запросит Basic Auth (та же пара), затем пароль агента из
     `../cybercore-agents/.local/agent1.txt`.

## Обслуживание

- `python deploy/public-edge/manage.py status` — контейнеры, срок TLS, проверка Basic Auth.
- `python deploy/public-edge/manage.py maintain` — продлить сертификат при необходимости,
  перезагрузить Caddy и проверить статус. Сертификат IP живёт около 160 часов, поэтому запускайте
  `maintain` каждые 12 часов через Планировщик заданий Windows (от пользователя Docker Desktop):
  программа — `python.exe`, аргументы — `"C:\...\geocontext\deploy\public-edge\manage.py" maintain`.
- `python deploy/public-edge/manage.py stop` — остановить публичный шлюз (приложение и данные
  остаются на месте).
- Вернуться к Tailscale: `python deploy/public-edge/manage.py stop`, затем
  `docker compose -f compose.yaml -f deploy/public-edge/compose.yaml --profile rag --profile acme down`
  (без `-v`, тома сохраняются), переключиться на `main` и запустить прежний стек с `tailscale serve`.

## Безопасность и ограничения

- RAG, Qdrant, Ollama и реранкер не публикуются; шлюз не имеет к ним маршрутов.
- Basic Auth обязателен на `:443` и `:8443`; без него приложение и агент отвечают 401. Заголовок
  `Authorization` удаляется перед upstream; тело запросов и пароли не попадают в журналы.
- При смене внешнего IP обновите `PUBLIC_HOST`, повторите `stage` и `up`.
- Нет ограничения частоты попыток входа на шлюзе; используйте длинный сгенерированный пароль.
- Второй агент «Вега» снаружи недоступен; используется только «Север».

# Доступ к своему узлу через Tailscale

С помощью Tailscale Serve кабинет и API можно открыть с устройств вашей частной сети. Для публикации в интернете предусмотрен [отдельный режим](production.md).

1. Подготовьте [локальный стенд](local-setup.md). Установите Tailscale на сервер и клиентские устройства, разрешите Serve для узла. Узнайте полное имя сервера в поле `Self.DNSName` команды `tailscale status --json`.
2. В корне GeoContext задайте в `.env` параметры ниже. Замените `<узел>` полным DNS-именем без завершающей точки.

   ```dotenv
   GEO_ALLOWED_HOSTS=geocontext.localhost;localhost;<узел>
   GEO_LOCAL_ORIGIN=https://<узел>
   GEO_PRIVATE_NETWORK=true
   ```

3. Запустите `.\scripts\start-local.ps1`. Для поиска по документам сначала [подготовьте модели](../deploy/rag/README.md) и добавьте ключ `-WithRag`.
4. Направьте трафик Serve в локальный шлюз:

   ```powershell
   tailscale serve --bg --https=443 http://127.0.0.1:18080
   tailscale serve status
   ```

5. С другого устройства в tailnet откройте `https://<узел>/health`, затем `https://<узел>`. Для входа нужен агент с HTTPS-адресом, доступным браузеру на этом устройстве. Адрес агента на `localhost` телефона указывает на сам телефон.

Если нужен переход с HTTP на HTTPS, у шлюза есть отдельный маршрут: `tailscale serve --bg --http=80 http://127.0.0.1:18083`. При конфликте привязки 80/443 в Windows проверьте порты сервиса `gateway` в корневом Compose. Для доступа только через Serve нужны публикации на loopback 18080 и 18083.

Проверяйте контейнеры командой `docker compose --profile rag ps`. Чтобы закрыть доступ через Serve, выполните `tailscale serve --https=443 off` и, если настраивали HTTP, `tailscale serve --http=80 off`. [Решение о частном доступе](adr/0014-private-tailscale.md).

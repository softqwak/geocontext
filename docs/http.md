# HTTP API 0.2

Базовый адрес — https://geocontext.localhost. POST требует Origin этого сайта. Тела запросов с полями передаются как JSON. Клиент хранит cookie автоматически. Время истечения сессии передаётся в секундах Unix.

| Метод и путь | Успех | Отказ |
|---|---|---|
| GET / | 302 к форме | — |
| GET /auth/login | 200 форма выбора, 302 в кабинет при активной сессии | — |
| POST /auth/start | 200, поле url и cookie попытки | 422 для неподходящего HTTPS-адреса |
| GET /auth/callback | 200, сценарий обмена | При ошибке доступен повторный вход |
| POST /api/geocontext/viewer/session | 204, cookie сессии | 401 при отказе проверки или повторе |
| GET /workspace | 200 личный кабинет | 302 к форме |
| GET /api/auth/me | 200, subject, serviceDid и expires | 401 |
| GET /api/auth/history | 200, массив time в UTC и action (SignedIn или SignedOut) | 401 |
| POST /api/auth/logout | 204, удаление cookie и отзыв сессии | — |
| GET /health | 200 при подключении к обеим базам | 503 |

Для начала передайте объект `{"agent":"https://agent1.localhost"}`. Браузер следует по url к агенту. При возврате значение state берётся из строки запроса, assertion декодируется из фрагмента URL. Обмен принимает объект с полями state и assertion. Вложенное утверждение содержит agentDid, timestamp, nonce, signature и payload. См. [протокол](architecture.md).

История возвращает до 50 действий от новых к старым. Фильтр по чужому DID не предусмотрен. Неверный Origin даёт 403, некорректный JSON — 400. При внутренней ошибке клиент получает 500 и correlationId для диагностики.

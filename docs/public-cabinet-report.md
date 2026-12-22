# Отчёт о реализации публичного кабинета Геоконтекста

Дата: 22 декабря 2026 года. Основание: [ТЗ публичного кабинета](public-cabinet-tz.md). Реализованы сторона Геоконтекста, production-кабинет и эксплуатационная конфигурация; репозиторий `cybercore-agent` не изменялся (проводной формат сверен с веткой `feature/viewer-assertion-v2` только на чтение).

## 1. Итог

- Публичная витрина остаётся на `https://geocontext.ru/` и отдаёт только `GET/HEAD /` с DID; `/health` и `/api/*` на ней закрыты.
- Кабинет размещён на отдельном origin `https://app.geocontext.ru/` с cookie `__Host-geo` без `Domain` и собственным `localStorage`.
- В публичном режиме вход выполняется только по `VIEWER-ASSERTION/2`; `VIEWER-ASSERTION/1` всегда отклоняется без fallback. Пароль агента на узел не передаётся.
- Конфигурация узла падает при небезопасных сочетаниях и не деградирует до `Disabled` или `/1`.
- RAG в публичной поставке выключен (`Rag__Enabled=false`), внутренние сервисы наружу не публикуются.

## 2. Геоконтекст (`geocontext`)

### Протокол и сервер
- Добавлены `ViewerV2` и `ViewerV2Signer`: канонические тела запроса/утверждения, строгий разбор JSON-конвертов без лишних и дублирующихся полей, проверка P-256/SHA-256 и P1363, меток `viewer-launch-request/2` и `viewer-assertion/2`, всех привязок запроса, `subject == agentDid`, `principalPresent=true`, окна времени и сроков.
- `Deployment` поддерживает `DeploymentMode=Public`, `AuthenticationMode=ViewerV2`, `PublicOrigin`, `LandingOrigin`, `SessionTtlSeconds`, `PublicAgents` (HTTPS-origin + подтверждённый DID), проверяет `AllowedHosts` и запрещает forwarded-заголовки, `LocalAgents` и невалидные ключи.
- Попытка входа `/2` хранится в `LoginAttemptsV2` с привязкой к браузеру, агенту, сервису, callback, state, challenge и SHA-256 подписанного запроса. Миграция `geo.db` — `user_version=7` через штатный `Upgrade()` с сохранением данных.
- Обмен атомарно погашает state, challenge и nonce и выдаёт сессию; повтор, параллельный обмен, чужая попытка/DID/callback/подпись и просрочка отклоняются. Cookie сессии `__Host-geo`: `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`, по умолчанию 1800 секунд.
- Выход через `DELETE /api/v1/session` и `POST /api/auth/logout` отзывает тикет и удаляет cookie.
- На хосте кабинета анонимно доступны только SPA-статика, `/login`, `/auth/callback`, `GET /health` без деталей и маршруты входа/выхода. Остальные `/api/v1/*`, `/api/v2/*`, `/api/documents*`, `/api/rag*`, `/api/account*` требуют сессию; неизвестные маршруты отдают 401/404.
- Включены совместимые `/api/v1/session*` и `/api/v1/materials*` с проверкой сессии и `Origin`; загрузка материалов и документов до 26 МБ, RAG-запросы до 64 КиБ, обычные API до 16 КиБ.
- Добавлены отдельные rate limit на начало/обмен входа и загрузку, сохранена глобальная квота 120 запросов за 10 секунд. CORS не включён; изменяющие методы требуют точный `Origin`; данные отдаются с `Cache-Control: no-store`.
- Журнал аудита пишет начало входа, вход/выход, отказы, повтор, неверный `Origin`, неподдерживаемый протокол, лимиты и события ключей без тел запросов, cookie, подписей и заголовков переадресации.
- Права владельца в публичной сессии вычисляются по явному списку подтверждённых DID, а не выдаются произвольному агенту.

### Тесты и документация
- Добавлены unit-тесты общих байтовых векторов и негативных случаев (`ViewerV2Tests`), тесты атомарного обмена (`StoreTests`), сквозной HTTP-сценарий публичного кабинета с отказом `/1`, чужим callback/DID/браузером, просрочкой и параллельным обменом (`PublicCabinetTests`).
- Обновлены `FoundationStoreTests` и `DocumentRunTests`.
- Добавлены [ADR 0025](adr/0025-public-cabinet.md), [проводной формат и векторы](viewer-v2-wire.md), [инструкция регистрации callback](agent-callback-registration.md). Обновлены `production.md`, `alpha.md`, `architecture.md`, `http.md`, `operations.md`, `viewer-v2.md`, `ADR 0005`, `CHANGELOG.md`, навигация docs и `docs/public-cabinet-tz.md`.

## 3. Кабинет (`geocontext-frontend`)

- Вход начинается через `POST /auth/start` с проверкой ответа и переходом только на полученный HTTPS-адрес агента; добавлены понятные сообщения для неверного адреса, неизвестного агента, лимита, отказа/просрочки подтверждения и недоступности API.
- `/auth/callback` удаляет фрагмент `#a=` до обмена, не логирует его, поддерживает `state` из query (совместимость) и из подписанного payload `/2`, не зацикливает переход при ошибке.
- Адрес агента запоминается в `localStorage` и восстанавливается после истечения сессии; при истечении сеанса пользователь возвращается на экран входа с сохранённым адресом.
- Обновлён production `Caddyfile`: строгий CSP (`default-src 'self'`, `script-src 'self'`, `style-src 'self' 'unsafe-inline'`, `connect-src 'self'`, `img-src 'self' data: blob:`, `frame-ancestors 'none'`, `base-uri 'none'`, `form-action 'self'`), HSTS и защитные заголовки, долгий кеш хешированных ассетов, `no-cache` для `index.html`, SPA fallback без перехвата `/api/*`, `/health`, `/auth/start` и статики; `/auth/callback` отдаёт SPA.
- Добавлены тесты извлечения `state` из payload `/2`, нового сценария входа через `POST /auth/start` и проверки production Caddyfile.

## 4. Production-эксплуатация (`deploy/production`)

- В `compose.yaml` добавлен сервис `frontend` с закрепляемым образом `FRONTEND_IMAGE`; `geocontext` работает в режиме `ViewerV2`, получает `OWNER_DID`, агента и параметры сессии; `Rag__Enabled=false`.
- Caddy обслуживает витрину и кабинет с TLS-ALPN-01 без порта 80, отклоняет неизвестный `Host`, выставляет защитные заголовки и CSP, переносит лимиты/таймауты API, документов и RAG, скрывает версии.
- `manage.py` валидирует `CABINET_HOST`, `OWNER_DID`, `PUBLIC_AGENT_URL`, `FRONTEND_IMAGE`, `SESSION_TTL_SECONDS`; `up` поднимает `geocontext`, `frontend`, `gateway`; `status` проверяет все три сервиса, оба сертификата и свежую резервную копию.
- Обновлены `.env.example`, `snapshots.py` (проверка остановки `frontend` перед восстановлением), `smoke.py` (два домена, витрина, кабинет, заголовки, SPA, `/health`, запрет `/auth/start` на frontend, сохранение DID) и тесты production-конфигурации.

## 5. Проверки

- .NET: 107 тестов пройдено (`67` unit, `6` integration, `34` RAG/HTTP).
- Python: 23 теста пройдено; для локального запуска `test_isolation` требуется переопределить `RAG_OPENAI_UPSTREAM=api.openai.com`, так как локальный `.env` содержит `api.deepseek.com`.
- Frontend: 77 тестов, проверка лицензий и production-сборка пройдены.
- Собраны образы `geocontext:public-1` и `geocontext-frontend:public-1`; `smoke.py` успешно прошёл проверку HTTPS, витрины, кабинета, изоляции, SPA-маршрутов, заголовков и сохранения DID после пересоздания контейнера.
- `caddy adapt` успешно проверен для production-конфигурации домена и frontend Caddyfile.

## 6. Ограничения и что не проверено

- Не выполнялась выкладка на домашний ПК владельца, выпуск сертификата Let's Encrypt для `app.geocontext.ru` и внешний вход реальным агентом с ПК и телефона.
- Не проверен полный цикл резервного копирования, восстановления на чистый узел и отката production-кабинета.
- Не проводилась визуальная проверка всех разделов SPA, карты и графиков под новым CSP в реальном браузере.
- Перед публикацией владелец должен добавить A-запись `app.geocontext.ru` → `188.243.152.49`, зарегистрировать пару «DID сервиса — `https://app.geocontext.ru/auth/callback`» в агенте, обновить `.env` и выполнить `up` после резервной копии.
- Публикация раскрывает домашний IP владельца; высокая доступность и защита от DDoS не обещаются.

# HTTP API

Таблица описывает локальный режим и общий протокол входа; особенности публичного режима — в разделе ниже. В локальном режиме базовый адрес — `https://geocontext.localhost:9443` ([локальный стенд](local-setup.md)), сайт документации — `https://docs.geocontext.localhost:9443`; на production — `https://geocontext.ru/docs/`. POST требует Origin этого сайта. Тела запросов с полями передаются как JSON. Клиент хранит cookie автоматически. Время истечения сессии передаётся в секундах Unix. Общий лимит публичного приложения составляет 120 запросов за 10 секунд; дополнительно действуют строгие лимиты на начало/обмен входа (`RateLimits:LoginPerMinute`, по умолчанию 30 в минуту) и загрузку документов/материалов (`RateLimits:UploadPerMinute`, по умолчанию 10 в минуту). При превышении возвращается 429 `application/problem+json`; 1024 активные попытки входа также дают 429 до освобождения места.

Лимиты тела: 16 КиБ для обычных API, 26 МБ для загрузки документов и материалов (файл до 25 МБ), 64 КиБ для RAG-запросов. Для публичного кабинета `DeploymentMode=Public`, `AuthenticationMode=ViewerV2`, `PublicOrigin=https://app.geocontext.ru`, `LandingOrigin=https://geocontext.ru`, а подтверждённые агенты задаются `PublicAgents__N__Name|Url|Did`. В публичном режиме запрос запуска `/2` подписывается ключом узла; обмен принимает только JSON-конверт `VIEWER-ASSERTION/2` и отклоняет `/1`. Формат — [viewer-v2-wire.md](viewer-v2-wire.md).

| Метод и путь | Успех | Отказ |
|---|---|---|
| POST /auth/start | 200, поле url и cookie попытки | 422 для неподходящего HTTPS-адреса |
| POST /api/geocontext/viewer/session | 204, cookie сессии | 401 при отказе проверки или повторе |
| GET /api/auth/me | 200, subject, name, serviceDid и expires | 401 |
| GET /api/auth/history | 200, массив time в UTC и action (SignedIn или SignedOut) | 401 |
| POST /api/auth/logout | 204, удаление cookie и отзыв сессии | — |
| GET /health | 200 при подключении к обеим базам | 503 |

Для начала передайте объект `{"agent":"https://valentinkuzichev.hub.cybercore-hub.ru/"}`. Допустим только HTTPS-origin реального агента без пути, параметров, фрагмента и учётных данных; локальный агент в поставку не входит. Клиент переходит по url к агенту. При возврате значение state берётся из строки запроса, assertion декодируется из фрагмента URL. Обмен принимает объект с полями state и assertion. Вложенное утверждение содержит agentDid, timestamp, nonce, signature и payload; сессия выдаётся только после успешной проверки подписи VIEWER-ASSERTION/1. См. [протокол](architecture.md) и [ADR 0022](adr/0022-external-agent-login.md). Расширенный кабинет развивается в отдельном GeoContext-Frontend; базовые страницы встроенного интерфейса, включая `/auth/login` и `/auth/callback`, обслуживаются самим сервером (см. раздел «Встроенный интерфейс»).

История возвращает до 50 действий от новых к старым. Фильтр по чужому DID не предусмотрен. Неверный Origin даёт 403, некорректный JSON — 400. При внутренней ошибке клиент получает 500 и correlationId для диагностики.

## Сервисная основа исследований API v2

Прежний маршрут `/api/research` и модель исследований 0.2 удалены без миграции ([ADR 0017](adr/0017-service-foundations.md)). Новая сервисная модель доступна под `/api/v2`, использует ту же сессию и `Origin`, возвращает ошибки `application/problem+json`, поддерживает `Idempotency-Key`, `If-Match`/ETag, непрозрачный `nextCursor` и `Cache-Control: no-store`. Полное описание модели, прав, форматов, синтетического набора и ограничений — в [сервисной основе](service-foundations.md).

Краткая карта маршрутов:

| Метод и путь | Назначение |
|---|---|
| `GET/PUT /api/v2/me/policy` | политика по умолчанию для будущих объектов (`PUT` требует `If-Match`) |
| `GET /api/v2/research` | доступные исследования (`q`, `scope`, `cursor`, `limit`) |
| `GET /api/v2/templates` | шаблоны (`q`, `scope`, `cursor`, `limit`; по умолчанию `scope=own`) |
| `POST /api/v2/research/start` | старт `empty`, `template` или `copy` (`Idempotency-Key`) |
| `GET/PUT /api/v2/research/{id}/{version}` | чтение и новая версия исследования (`If-Match`) |
| `POST /api/v2/research/{id}/{version}/questions` | новый вопрос и версия исследования (`If-Match`, `Idempotency-Key`) |
| `POST /api/v2/research/{id}/{version}/questions/link` | добавить версию вопроса по ссылке (`If-Match`) |
| `POST /api/v2/research/{id}/{version}/templates` | сохранить собственный шаблон (`Idempotency-Key`) |
| `GET /api/v2/templates/{id}/{version}` | чтение версии шаблона |
| `POST /api/v2/materials/pdf` | multipart: файл PDF и необязательная JSON-политика; заголовок Idempotency-Key. Возвращает подписанный материал с текстом и SHA-256 оригинала. |
| `GET /api/v2/materials/{id}/{version}/pdf` | оригинал PDF с проверкой доступа к версии и поддержкой Range |
| `POST /api/v2/materials`, `GET/PUT /api/v2/materials/{id}/{version}` | материалы `document`/`geojson` |
| `GET/PUT /api/v2/questions/{id}/{version}` | чтение и изменение вопроса (`If-Match`) |
| `POST /api/v2/questions/{id}/{version}/materials` | привязать материал (`If-Match`) |
| `PUT/DELETE /api/v2/questions/{id}/{version}/materials/{materialId}` | явно обновить или отвязать версию материала (`If-Match`) |
| `POST /api/v2/questions/{id}/{version}/derive` | производный вопрос (`Idempotency-Key`) |
| `POST /api/v2/objects/{id}/{version}/coauthor` | явная подпись соавтора (`If-Match`) |
| `POST /api/v2/objects` | создание объекта расширяемого вида (`Idempotency-Key`) |
| `GET /api/v2/objects/{id}/{version}` | чтение объекта любого вида |
| `POST /api/v2/drafts` | создать черновик (`Idempotency-Key`) |
| `GET/PATCH/DELETE /api/v2/drafts/{id}` | чтение, изменение (`If-Match`) и удаление черновика |
| `POST /api/v2/drafts/{id}/sign` | первая подпись черновика (`Idempotency-Key`) |
| `POST /api/v2/research/{id}/{version}/runs` | запуск исследования текущим агентом (`Idempotency-Key`) |
| `GET /api/v2/research/{id}/runs`, `GET /api/v2/research/{id}/divergence` | история и расхождение с последним запуском |
| `GET /api/v2/runs/{id}/{version}` | чтение версии запуска |
| `GET /api/v2/reports/{id}/{version}` | подписанный отчёт с проверкой доступа |
| `GET/POST /api/v2/statements`, `GET /api/v2/statements/{id}/{version}` | утверждения: список, принятие/новая версия (`Idempotency-Key`), чтение |
| `GET /api/v2/search`, `GET /api/v2/environment` | поиск и окружение контрагентов |
| `GET/POST/DELETE /api/v2/counterparties` | связи контрагентов (`GET` поддерживает `includeRevoked`) |
| `POST /api/v2/demo/seed` | явное создание синтетического набора |

Синтетический набор для DID текущего агента создаётся один раз при первом чтении `/api/v2` (или явно через `/api/v2/demo/seed`): исследования с разными авторами и подписантами, контрагенты, разные политики, геослой GeoJSON, шаблон, запуски, отчёты, утверждение по двум исследованиям и скрытый объект. Без сессии маршруты `/api/v2` возвращают 401 `unauthenticated`.

Production-кабинет использует сессию через совместимые маршруты `/api/v1/session` (чтение, выход и вход на `/api/v1/session/login`), необязательный список настроенных агентов `GET /api/v1/session/agents` и чтение/загрузку библиотеки материалов `/api/v1/materials`. В локальном режиме SPA после входа получает утверждение `/1` через `/api/viewer/open`; в публичном режиме сервер перенаправляет на `/api/viewer/v2/request?req=...` выбранного подтверждённого агента и принимает только `/2`. После возврата SPA обрабатывает `/auth/callback`: удаляет фрагмент `#a=`, берёт `state` из query или из подписанного payload, отправляет `state` и `assertion` в `POST /api/geocontext/viewer/session` и получает cookie `__Host-geo`. Без параметра `agent` маршрут отдаёт HTML-страницу с настроенными агентами и формой ввода ссылки. Пароль вводится только на странице агента.

### Совместимые маршруты кабинета `/api/v1`

| Метод и путь | Назначение |
|---|---|
| `GET /api/v1/session` | 200: текущий агент (`id`, `name`), `expiresAt`, `capabilities` (`viewNode`, `manageNode`, `manageRag`, `manageKeys`) и `demo: false`; 401 без сессии |
| `GET /api/v1/session/avatar` | 200: `{avatar}` — data URL аватара текущего агента из его публичной кибервизитки (полноразмерный `avatarFull`, резерв — `avatarThumb`) или `null`, если аватар недоступен; 401 без сессии |
| `DELETE /api/v1/session` | 204: выход, отзыв тикета и удаление cookie |
| `GET /api/v1/session/agents` | 200: настроенные и добавленные агенты входа `{items: [{name, url}]}` |
| `GET /api/v1/session/agents/avatars` | 200: аватары агентов входа `{items: [{url, avatar}]}`; `avatar` — безопасный data URL или `null`; анонимно, только для настроенных агентов |
| `GET /api/v1/session/login?agent=...` | без `agent` — HTML-страница выбора агента; с `agent` — 302 на запуск входа у агента; 400 для недопустимого HTTPS-адреса |
| `GET /api/v1/materials` | 200: материалы владельца `{items, nextCursor}` (`cursor`, `limit`) |
| `POST /api/v1/materials/search` | 200: поиск материалов `{items: [{material, excerpt}], nextCursor}`; тело `{query?, cursor?}` |
| `GET /api/v1/materials/{id}/versions` | 200: доступные версии материала от новых к старым `{items, nextCursor}` (`cursor`, `limit`) |
| `GET /api/v1/materials/{id}/{version}` | 200: карточка версии материала; 404 для недоступной версии |
| `GET /api/v1/materials/{id}/{version}/content` | 200: содержимое GeoJSON (`application/geo+json`) или текстового материала |
| `POST /api/v1/materials` | 201: загрузка файла `multipart/form-data` в поле `file`; `.geojson` создаёт материал `geojson`, остальные — текстовый `document`; 413 при превышении размера, 422 для некорректной формы или JSON |

Маршруты требуют сессионную cookie и для изменяющих запросов точный `Origin`; при отозванном доверии агента возвращается 403 `forbidden`, в публичном режиме загрузка дополнительно ограничена лимитом `RateLimits:UploadPerMinute`.

### Публичный кабинет и витрина

- Витрина `https://geocontext.ru/`: только `GET/HEAD /` — самостоятельная страница-навигатор проекта: краткий первый экран с анимированной демонстрационной картой, ссылки на кабинет, документацию `https://geocontext.ru/docs/`, хаб Cybercore и репозитории, а также анимированные схемы «пересечение → цитата → вывод» и постоянный DID узла; сценариев и внешних ресурсов нет, CSP публичного режима разрешает встроенную `data:`-иконку. `/health`, `/api/*`, `/auth/*` отдают 404. В индексных данных и ответах нет внутренних параметров.
- Кабинет `https://app.geocontext.ru/`: анонимно доступны SPA-статика, `/login`, `/auth/callback`, `GET /health` (только 200/503 без подробностей), `GET /api/v1/session/login`, `GET /api/v1/session/agents`, `GET /api/v1/session/agents/avatars`, `POST /auth/start`, `POST /api/geocontext/viewer/session`, `DELETE /api/v1/session`, `POST /api/auth/logout`. Остальные `/api/v1/*`, `/api/v2/*`, `/api/documents*`, `/api/rag*`, `/api/account*` без сессии возвращают 401; неизвестные маршруты — 401/404 без деталей.
- Все изменяющие методы требуют точного `Origin` кабинета; ответ 403 при несовпадении. Ответы с данными пользователя отдают `Cache-Control: no-store`. Cookie сессии `__Host-geo`: `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`, без `Domain`, срок `SessionTtlSeconds` (по умолчанию 1800).
- Публичный режим разделяет владельца узла (`OwnerDid` / `OWNER_DID`) и доверенных агентов входа (`PublicAgents`, `public-agents.json`, автоматически добавленные при `autoTrust`). Войти могут DID владельца и доверенных агентов; права управления узлом (`/api/v2/node*`, `/api/v2/agents*`, `/api/v2/operations*` и флаги `viewNode`/`manageNode`/`manageRag`/`manageKeys` в `/api/v1/session`) получает только владелец. Доверенный агент работает только со своими данными под собственным DID; на управляющие маршруты он получает 403 `owner_required`. Агент с `legacyV1=true` (определяется при добавлении по ответу `/api/viewer/v2/request?req=`; также поле `LegacyV1` в `PublicAgents`) входит через `/api/viewer/open` и `VIEWER-ASSERTION/1` с привязкой попытки к браузеру, DID, сервису и callback ([ADR 0029](adr/0029-legacy-agent-v1.md)); для остальных публичный режим принимает только `/2`. Неизвестный агент получает 400/422 с понятной ошибкой и создаёт заявку. Владелец управляет реестром через `GET /api/v2/agents`, `POST /api/v2/agents` (`name`, `url`; `did` необязателен — DID определяется автоматически), `POST /api/v2/agents/remove`, `POST /api/v2/agents/requests/dismiss` и `POST /api/v2/agents/settings` (`{"autoTrust":true|false}`, по умолчанию `false`); при недоступном агенте подтверждение возвращает 422 `did_unresolved`. В публичном режиме ответы с ошибками входа не раскрывают внутренние детали.
- При удалении добавленного через кабинет доверенного агента его DID перестаёт быть доверенным для всех уже открытых сессий: следующий запрос к данным и совместимым API (`/api/v2`, `/api/v1/materials`, документам и RAG) получает 403 `forbidden` без изменения состояния. Сессии владельца и других доверенных агентов сохраняют доступ. Изменения реестра `public-agents.json` становятся видимыми и подтверждаются в аудите только после успешной атомарной замены файла; ошибка записи возвращает 503 `unavailable` и не меняет список в памяти и на диске.
- События аудита: `LoginStarted=1100`, `SignedIn=1101`, `SignedOut=1102`, `LlmKeySet=1201`, `LlmKeyRemoved=1202`, `ServiceKeyCreated=1203`, `AgentTrusted=1204`, `AgentRemoved=1205`, `AgentPolicyChanged=1206`, отказы `1401–1410`. Журнал хранит только код, время UTC, серверный correlationId и DID после подтверждения; тела запросов, cookie, подписи, `challenge` и заголовки переадресации не записываются.

## Личный кабинет API v2

Маршруты кабинета используют ту же сессию и возвращают ошибки `application/problem+json`. Полный контракт — в [ADR 0023](adr/0023-personal-account.md), [ADR 0024](adr/0024-external-llm.md) и контракте кабинета `geocontext-fronted`.

| Метод и путь | Назначение |
|---|---|
| `GET /api/v2/me/stats?period=7d\|30d\|all&timezone=...` | личная статистика текущего агента по исследованиям, материалам, запускам и отчётам |
| `GET /api/v2/node` | состояние API, SQLite, RAG, объёмы хранилища, локальные модели (`models`: эмбеддинги, реранкер, внешняя генерация), состояние ключа без секрета; сервис `rag` отдельно сообщает `configured` (включён в настройках), `available` (сервис ответил на health), `modelsReady` и `status`, а общий статус не равен `ok`, если включённый сервис недоступен или модели готовы не полностью |
| `GET /api/v2/node/models` | состояние локальных моделей эмбеддингов и реранкера и выбранного провайдера генерации без секретов (готовность, размерность, источник `bundled`/`local`, внешний ключ) |
| `GET/PUT /api/v2/node/rag` | чтение и сохранение настроек локального RAG (`version` для контроля конфликтов, 422 с `fieldErrors`, признак переиндексации) |
| `GET /api/v2/node/operations`, `GET /api/v2/operations` | каталог и журнал операций; неподключённые операции помечены `not_connected` |
| `POST /api/v2/operations`, `GET /api/v2/operations/{id}` | запуск операций отвечает 503 `not_connected`; чтение неизвестной операции — 404 `not_found` |
| `PUT /api/v2/node/llm/key` | сохранение write-only API-ключа внешнего LLM (`Idempotency-Key`, 200 с `configured/provider/model/updatedAt`, 422 с `fieldErrors`) |
| `DELETE /api/v2/node/llm/key` | удаление сохранённого ключа, 204 |
| `GET /api/v2/agents` | реестр доверенных агентов для владельца: `ownerDid`, `items`, `requests`, `autoTrust` |
| `POST /api/v2/agents` | добавить или подтвердить агента (`name`, `url`, необязательный `did`); 409 при дубликате, 422 `did_unresolved` при недоступном агенте |
| `POST /api/v2/agents/remove`, `POST /api/v2/agents/requests/dismiss` | удалить добавленного через кабинет агента или скрыть заявку (`url`) |
| `POST /api/v2/agents/settings` | переключить автодоверие новых агентов (`{"autoTrust": true\|false}`) |

Ключ шифруется ASP.NET Data Protection и хранится в `geo.db` вместе с настройками (таблица `AccountSettings`); текущая схема `geo.db` — `user_version=8` (миграция 7 добавляет `LoginAttemptsV2`). Секрет не возвращается и не журналируется. Маршруты `/api/v2/node*`, `/api/v2/agents*` и `/api/v2/operations*` доступны только владельцу узла; в публичном режиме доверенный агент получает на них 403 `owner_required`. При генерации API передаёт параметры поставщика во внутренний RAG, а RAG выходит к OpenAI-совместимому API только через `rag-relay` (`RAG_OPENAI_UPSTREAM`). Запуск исследования (`POST /api/v2/research/{id}/{version}/runs`) вызывает `RagResearchRunner`: он отправляет вопрос, материалы и утверждения-контексты в `POST /v1/generate` RAG-сервиса; сообщения промпта, ответ модели, поставщик, модель, расход токенов и тайминги сохраняются в поле `model` отчёта и копируются в основание утверждения. Статистика LLM пока содержит нулевые токены и не возвращает оценку стоимости, пока вызовы моделей не журналируются в хранилище.

## Встроенный интерфейс

Сервер обслуживает базовые Razor Pages без отдельной сборки: `GET /` (обзор или публичная витрина на хосте витрины), `GET /auth/login`, `GET /auth/callback`, `GET /auth/logout`, `GET /research`, `GET /workspace` (тот же список исследований), `GET /research/{id}/{version}`, `GET /reports/{id}/{version}`, `GET /runs/{id}/{version}`, `GET /results/{id}/{version}` (тот же экран запуска), `GET /documents`, `GET /documents/{id}/{version}`, `GET /materials/{id}/{version}`, `GET /search?q=...`, `GET /history`, `GET /settings`, `POST /ask`, `POST /documents?handler=upload`, `POST /auth/logout`; статика — `/ui.css` и `/ui.js`. Страницы используют те же cookie сессии, прикладные сервисы и проверки прав, что и API. Чтение, поиск и ввод текста не создают версий; вопрос по документу и загрузка выполняются только по явной отправке формы. Прямые ссылки на запуск, отчёт, документ и материал проверяют права и остаются неизменными после повторных запусков. При недоступном или отключённом RAG форма сообщает об ошибке, а сохранённые результаты и локальные исследования остаются доступны в рамках сессии. В публичном режиме витрина на `LandingOrigin` по-прежнему отдаёт самостоятельную страницу без сценариев и внешних ресурсов. Решение — [ADR 0026](adr/0026-embedded-ui.md).

## Документы и RAG

Маршруты требуют ту же сессию и Origin для изменяющих запросов. Документ — версия вида `document` с полями `document.sha256`, `document.mime`, `document.size`, `document.origin`; оригинал хранится в `data/documents/<sha256>`. Состояния индексации: `pending`, `queued`, `ingesting`, `indexed`, `error`, `excluded`. При `Rag:Enabled=false` загрузка и чтение работают, поиск и запуск возвращают 503.

| Метод и путь | Успех | Отказ |
|---|---|---|
| GET /api/documents | 200, последние версии документов владельца и состояние | 401 |
| POST /api/documents | 202, `multipart/form-data` с `file` и необязательным `previous` (JSON адреса) создаёт версию и ставит индексацию | 401, 413 при превышении размера, 422 для типа/пустой формы |
| GET /api/documents/{id}/{version} | 200, метаданные и состояние; активное задание опрашивается в RAG | 401, 404 |
| GET /api/documents/{id}/{version}/content | 200, оригинал файла | 401, 404 |
| POST /api/documents/{id}/{version}/index | 200, повторная индексация | 401, 404, 422, 503 |
| DELETE /api/documents/{id}/{version}/index | 200, версия исключена из активного поиска, история сохранена | 401, 403, 404, 503 |
| POST /api/rag/search | 200, `{hits, indexVersion, rerankerUsed, warning}`; тело `{query, context?, documents?, topK?, rerank?}`; при отсутствии контекста и документов ищет по последним версиям всех документов владельца | 401, 422, 503 |
| POST /api/rag/document-runs | 200, [отчёт по версии](rag/README.md) или сохранённый сбой. Тело `{document: {id, version}, question, mode?, topK?}` | 401, 404, 409, 422, 503 |
| GET /api/rag/runs/{id}/{version} | 200, сохранённый отчёт владельца по адресу запуска | 401, 404 |
| POST /api/rag/runs | 200, поток NDJSON: `sources`, `token`, `done {run, result, citations}` или `error {run, code, message}`; тело `{problem, context, mode?, topK?}` | 401, 422 |

RAG-запуск сохраняется как запуск с методом `rag` и версией `1`, параметрами `mode/topK/provider/model/indexVersion/promptVersion` и результатом с массивом `citations`. Каждый `[n]` в тексте обязан иметь цитату, а каждая цитата — указывать на версию документа из контекста. При ошибке проверки, недоступности RAG или разрыве соединения сохраняется запуск с `failure` без результата. Подробности — [ADR 0013](adr/0013-rag-dotnet-implementation.md).

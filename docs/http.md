# HTTP API

Таблица относится к локальному режиму. В публичной поставке Caddy разрешает только GET и HEAD для `/`, где отдаётся информационная страница с DID. Остальные маршруты закрыты, включая `/health`. Общий лимит приложения составляет 120 запросов за 10 секунд, при превышении возвращается 429. В локальном режиме 1024 активные попытки блокируют новый POST /auth/start с кодом 429 до освобождения места.

Базовый адрес — https://geocontext.localhost. POST требует Origin этого сайта. Тела запросов с полями передаются как JSON. Клиент хранит cookie автоматически. Время истечения сессии передаётся в секундах Unix.

| Метод и путь | Успех | Отказ |
|---|---|---|
| POST /auth/start | 200, поле url и cookie попытки | 422 для неподходящего HTTPS-адреса |
| POST /api/geocontext/viewer/session | 204, cookie сессии | 401 при отказе проверки или повторе |
| GET /api/auth/me | 200, subject, serviceDid и expires | 401 |
| GET /api/auth/history | 200, массив time в UTC и action (SignedIn или SignedOut) | 401 |
| POST /api/auth/logout | 204, удаление cookie и отзыв сессии | — |
| GET /health | 200 при подключении к обеим базам | 503 |

Для начала передайте объект `{"agent":"https://valentinkuzichev.hub.cybercore-hub.ru/"}`. Допустим только HTTPS-origin реального агента без пути, параметров, фрагмента и учётных данных; локальный агент в поставку не входит. Клиент переходит по url к агенту. При возврате значение state берётся из строки запроса, assertion декодируется из фрагмента URL. Обмен принимает объект с полями state и assertion. Вложенное утверждение содержит agentDid, timestamp, nonce, signature и payload; сессия выдаётся только после успешной проверки подписи VIEWER-ASSERTION/1. См. [протокол](architecture.md) и [ADR 0022](adr/0022-external-agent-login.md). Маршрут `/auth/callback` и страницы кабинета относятся к отдельному GeoContext-Frontend.

История возвращает до 50 действий от новых к старым. Фильтр по чужому DID не предусмотрен. Неверный Origin даёт 403, некорректный JSON — 400. При внутренней ошибке клиент получает 500 и correlationId для диагностики.

## Сервисная основа исследований API v2

Прежний маршрут `/api/research` и модель исследований 0.2 удалены без миграции ([ADR 0017](adr/0017-service-foundations.md)). Новая сервисная модель доступна под `/api/v2`, использует ту же сессию и `Origin`, возвращает ошибки `application/problem+json`, поддерживает `Idempotency-Key`, `If-Match`/ETag, непрозрачный `nextCursor` и `Cache-Control: no-store`. Полное описание модели, прав, форматов, синтетического набора и ограничений — в [сервисной основе](service-foundations.md).

Краткая карта маршрутов:

| Метод и путь | Назначение |
|---|---|
| `GET /api/v2/research` | доступные исследования (`q`, `scope`, `cursor`, `limit`) |
| `POST /api/v2/research/start` | старт `empty`, `template` или `copy` (`Idempotency-Key`) |
| `GET/PUT /api/v2/research/{id}/{version}` | чтение и новая версия исследования (`If-Match`) |
| `POST /api/v2/materials`, `GET/PUT /api/v2/materials/{id}/{version}` | материалы `document`/`geojson` |
| `GET/PUT /api/v2/questions/{id}/{version}` и `.../materials` | вопрос и привязка версий материалов |
| `POST /api/v2/objects/{id}/{version}/coauthor` | явная подпись соавтора |
| `POST /api/v2/research/{id}/{version}/templates` | сохранить собственный шаблон |
| `POST /api/v2/drafts`, `POST /api/v2/drafts/{id}/sign` | черновик и первая подпись |
| `POST /api/v2/research/{id}/{version}/runs` | запуск исследования текущим агентом (`Idempotency-Key`) |
| `GET /api/v2/research/{id}/runs`, `GET /api/v2/research/{id}/divergence` | история и расхождение с последним запуском |
| `GET /api/v2/reports/{id}/{version}` | подписанный отчёт с проверкой доступа |
| `GET/POST /api/v2/statements`, `GET /api/v2/statements/{id}/{version}` | утверждения: список, принятие/новая версия (`Idempotency-Key`), чтение |
| `GET /api/v2/search`, `GET /api/v2/environment` | поиск и окружение контрагентов |
| `GET/POST/DELETE /api/v2/counterparties` | связи контрагентов |
| `POST /api/v2/demo/seed` | явное создание синтетического набора |

Синтетический набор для DID текущего агента создаётся один раз при первом чтении `/api/v2` (или явно через `/api/v2/demo/seed`): исследования с разными авторами и подписантами, контрагенты, разные политики, геослой GeoJSON, шаблон, запуски, отчёты, утверждение по двум исследованиям и скрытый объект. Без сессии маршруты `/api/v2` возвращают 401 `unauthenticated`.

Production-кабинет использует сессию через совместимые маршруты `/api/v1/session` (чтение, выход и вход на `/api/v1/session/login`), необязательный список настроенных агентов `GET /api/v1/session/agents` и чтение библиотеки материалов `/api/v1/materials`; после входа через агента SPA обрабатывает `/auth/callback` и обменивает подтверждение на cookie сессии через `POST /api/geocontext/viewer/session`. По умолчанию список агентов пуст. Страница входа кабинета принимает HTTPS-ссылку реального агента, например на хабе; `/api/v1/session/login?agent=...` проверяет, что это HTTPS-origin без пути и параметров, и перенаправляет на `/api/viewer/open` выбранного агента. Без параметра `agent` маршрут отдаёт HTML-страницу с настроенными агентами и формой ввода ссылки. Пароль вводится только на странице агента.

## Личный кабинет API v2

Маршруты кабинета используют ту же сессию и возвращают ошибки `application/problem+json`. Полный контракт — в [ADR 0023](adr/0023-personal-account.md), [ADR 0024](adr/0024-external-llm.md) и контракте кабинета `geocontext-fronted`.

| Метод и путь | Назначение |
|---|---|
| `GET /api/v2/me/stats?period=7d\|30d\|all&timezone=...` | личная статистика текущего агента по исследованиям, материалам, запускам и отчётам |
| `GET /api/v2/node` | состояние API, SQLite, RAG, объёмы хранилища, локальные модели (`models`: эмбеддинги, реранкер, внешняя генерация), состояние ключа без секрета |
| `GET /api/v2/node/models` | состояние локальных моделей эмбеддингов и реранкера и выбранного провайдера генерации без секретов (готовность, размерность, источник `bundled`/`local`, внешний ключ) |
| `GET/PUT /api/v2/node/rag` | чтение и сохранение настроек локального RAG (`version` для контроля конфликтов, 422 с `fieldErrors`, признак переиндексации) |
| `GET /api/v2/node/operations`, `GET /api/v2/operations` | каталог и журнал операций; неподключённые операции помечены `not_connected` |
| `PUT /api/v2/node/llm/key` | сохранение write-only API-ключа внешнего LLM (`Idempotency-Key`, 200 с `configured/provider/model/updatedAt`, 422 с `fieldErrors`) |
| `DELETE /api/v2/node/llm/key` | удаление сохранённого ключа, 204 |

Ключ шифруется ASP.NET Data Protection и хранится в `geo.db` вместе с настройками (`AccountSettings`, схема `user_version=6`); секрет не возвращается и не журналируется. При генерации API передаёт параметры поставщика во внутренний RAG, а RAG выходит к OpenAI-совместимому API только через `rag-relay` (`RAG_OPENAI_UPSTREAM`). Запуск исследования (`POST /api/v2/research/{id}/{version}/runs`) вызывает `RagResearchRunner`: он отправляет вопрос, материалы и утверждения-контексты в `POST /v1/generate` RAG-сервиса; сообщения промпта, ответ модели, поставщик, модель, расход токенов и тайминги сохраняются в поле `model` отчёта и копируются в основание утверждения. Статистика LLM пока содержит нулевые токены и не возвращает оценку стоимости, пока вызовы моделей не журналируются в хранилище.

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

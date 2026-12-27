# HTTP API

## Общие правила

- **Базовый адрес:** `https://app.geocontext.ru`.
- **Аутентификация:** cookie сессии `__Host-geo`, устанавливается после входа через агента. Отправляйте запросы с `credentials: "same-origin"` (или `include` при том же origin).
- **Origin:** изменяющие методы (`POST`, `PUT`, `PATCH`, `DELETE`) требуют точный `Origin: https://app.geocontext.ru`. CORS не включён.
- **Формат:** JSON UTF-8 (`Content-Type: application/json`), если явно не указано иное. Даты — RFC 3339 в UTC, идентификаторы — UUID, время истечения сессии — Unix-секунды.
- **Кэширование:** ответы с пользовательскими данными содержат `Cache-Control: no-store`.
- **Версии:** изменяемые объекты адресуются `{id}/{version}`; изменения защищены `ETag` / `If-Match`.
- **Создание:** операции создания, запуска и первой подписи требуют `Idempotency-Key`.
- **Пагинация:** параметры `cursor` и `limit`; ответ содержит `{items, nextCursor}`, где `nextCursor = null` означает конец. По умолчанию `limit=20`, максимум `100`.
- **Ошибки:** `application/problem+json` с полями `type`, `title`, `status`, `code`, `detail`, `correlationId`, при валидации — `fieldErrors`.

Коды ошибок:

| HTTP | `code` | Когда возникает |
|---|---|---|
| 400 | `invalid_request` | Некорректный JSON, параметр, курсор или заголовок |
| 401 | `unauthenticated` | Нет сессии или она истекла |
| 403 | `forbidden` / `owner_required` | Нет прав на действие, доверие отозвано или требуется владелец узла |
| 404 | `not_found` | Объект не найден или скрыт правами |
| 409 | `conflict` | Конфликт идемпотентности или состояния |
| 412 | `version_conflict` | `If-Match` не совпадает с текущим `ETag` |
| 413 | `too_large` | Превышен лимит размера тела/файла |
| 422 | `validation_failed` | Ошибка валидации, смотрите `fieldErrors` |
| 429 | `rate_limited` | Превышен лимит запросов |
| 503 | `unavailable` / `not_connected` | Недоступна зависимость или операция ещё не подключена |

Лимиты: обычные API — 16 КиБ тела; загрузка документов/материалов — 26 МБ тела и файл до 25 МБ; RAG-запросы — 64 КиБ. Общий лимит — 120 запросов за 10 секунд; вход и обмен — 30 в минуту; загрузка — 10 в минуту.

## Вход, сессия и профиль

| Метод и путь | Назначение | Ответ |
|---|---|---|
| `GET /health` | Проверка доступности API и баз | `200` или `503`, без подробностей |
| `GET /api/v1/session/agents` | Список агентов для входа | `200 {items:[{name,url}]}` |
| `GET /api/v1/session/login?agent=...` | Без `agent` — HTML-страница выбора; с `agent` — `302` на запуск входа | HTML / `302` / `400` |
| `POST /auth/start` | Начать вход | `200 {url}`, cookie `__Host-attempt` |
| `POST /api/geocontext/viewer/session` | Обменять утверждение на сессию | `204`, cookie `__Host-geo` |
| `GET /api/v1/session` | Сессия и capabilities | `200`, `401` |
| `DELETE /api/v1/session` | Выход | `204` |
| `GET /api/auth/me` | DID, имя и срок текущей сессии | `200 {subject,name,expires,serviceDid}`, `401` |
| `GET /api/auth/history` | Последние до 50 действий `SignedIn`/`SignedOut` | `200 [{time,action}]`, `401` |
| `POST /api/auth/logout` | Выход | `204` |

Пример начала входа:

```http
POST /auth/start HTTP/1.1
Host: app.geocontext.ru
Origin: https://app.geocontext.ru
Content-Type: application/json

{"agent":"https://kuzichev.qwak.space"}
```

```json
{ "url": "https://kuzichev.qwak.space/api/viewer/v2/request?req=..." }
```

Обмен:

```http
POST /api/geocontext/viewer/session HTTP/1.1
Host: app.geocontext.ru
Origin: https://app.geocontext.ru
Content-Type: application/json

{"state":"<43 символа Base64Url>","assertion":{"version":2,"agentDid":"did:cybercore:...","timestamp":1766400001,"nonce":"...","signature":"...","payload":"..."}}
```

Пример сессии:

```json
{
  "agent": { "id": "did:cybercore:...", "name": "kuzichev" },
  "expiresAt": "2026-12-24T15:30:00.0000000Z",
  "capabilities": {
    "viewNode": true,
    "manageNode": true,
    "manageRag": true,
    "manageKeys": true
  },
  "demo": false
}
```

## Совместимые материалы `/api/v1/materials`

Удобны для простой библиотеки материалов и загрузки файлов.

| Метод и путь | Назначение |
|---|---|
| `GET /api/v1/materials` | Материалы владельца `{items, nextCursor}` (`cursor`, `limit`) |
| `POST /api/v1/materials/search` | Поиск `{items:[{material,excerpt}],nextCursor}`; тело `{query?,cursor?}` |
| `GET /api/v1/materials/{id}/versions` | Доступные версии материала от новых к старым |
| `GET /api/v1/materials/{id}/{version}` | Карточка версии |
| `GET /api/v1/materials/{id}/{version}/content` | Содержимое: `application/geo+json` или текст |
| `POST /api/v1/materials` | `multipart/form-data`, поле `file`: `.geojson` создаёт `geojson`, остальные — текстовый `document`; `201` |

Элемент списка материалов имеет поля `key`, `name`, `createdAt`, `kind`, `mediaType`, `indexStatus`.

## Исследования и вопросы API v2

В новых адресах используются `{id, versionId}` с двумя UUID. В пути на месте `{version}` передавайте UUID версии или номер старой версии. Исследование и шаблон содержат один или несколько вопросов. Операции `/questions` и `/questions/link` добавляют вопрос в конец состава новой версии исследования, а `PUT` меняет упорядоченный список вопросов.

| Метод и путь | Назначение | Тело / примечания |
|---|---|---|
| `GET /api/v2/me/policy` | Политика по умолчанию для новых корневых объектов | Возвращает `{permissions,version,updatedAt,etag}` |
| `PUT /api/v2/me/policy` | Изменить политику по умолчанию | `{permissions:{view,use,derive,supplement}}`, `If-Match` |
| `GET /api/v2/research` | Доступные последние версии исследований | `q`, `scope=accessible\|own\|counterparties`, `cursor`, `limit` |
| `GET /api/v2/templates` | Шаблоны | `q`, `scope=own\|environment\|all` (по умолчанию `own`), `cursor`, `limit` |
| `GET /api/v2/search` | Поиск по доступным объектам | `q`, `type`, `scope`, `cursor`, `limit` |
| `GET /api/v2/environment` | Объекты активных контрагентов | `q`, `type`, `counterpartyDid`, `cursor`, `limit` |
| `POST /api/v2/research/start` | Старт исследования | `mode=empty\|template\|copy`; `Idempotency-Key` |
| `GET /api/v2/research/{id}/{version}` | Чтение исследования | `ETag` |
| `PUT /api/v2/research/{id}/{version}` | Новая версия исследования | `{title?, questions?: [{id,versionId}], additionalFields?, clearAdditionalFields?}`, `If-Match` |
| `POST /api/v2/research/{id}/{version}/questions` | Создать и добавить вопрос | `{text, materials?: [address], statements?: [StatementContext], policy?}`, `If-Match`, `Idempotency-Key` |
| `POST /api/v2/research/{id}/{version}/questions/link` | Добавить вопрос по ссылке | `{question:{id,versionId}}`, `If-Match` |
| `POST /api/v2/research/{id}/{version}/templates` | Сохранить шаблон из исследования | `{title?}`, `Idempotency-Key` |
| `GET /api/v2/templates/{id}/{version}` | Чтение шаблона | |
| `GET /api/v2/questions/{id}/{version}` | Чтение вопроса | |
| `PUT /api/v2/questions/{id}/{version}` | Изменить текст вопроса и контексты | `{text?, statements?}`, `If-Match` |
| `POST /api/v2/questions/{id}/{version}/materials` | Привязать материал | `{material:{id,versionId}}`, `If-Match` |
| `PUT /api/v2/questions/{id}/{version}/materials/{materialId}` | Заменить версию привязанного материала | `{material:{id,versionId}}`, `If-Match` |
| `DELETE /api/v2/questions/{id}/{version}/materials/{materialId}` | Отвязать материал | `If-Match` |
| `POST /api/v2/questions/{id}/{version}/derive` | Производный вопрос | `{text?}`, `Idempotency-Key` |

Шаблон применяется через `POST /api/v2/research/start` с `mode=template` и адресом шаблона.

### Создание материалов v2

```http
POST /api/v2/materials HTTP/1.1
Host: app.geocontext.ru
Origin: https://app.geocontext.ru
Content-Type: application/json
Idempotency-Key: 7b0b43a8-...

{
  "kind": "document",
  "title": "Регламент охранной зоны",
  "mediaType": "text/plain",
  "text": "В границах охранной зоны запрещены земляные работы..."
}
```

Для GeoJSON:

```json
{
  "kind": "geojson",
  "title": "Охранная зона",
  "mediaType": "application/geo+json",
  "geoJson": { "type": "FeatureCollection", "features": [] }
}
```

Ответ `201` содержит `ObjectView`, заголовки `Location` и `ETag`. `PUT /api/v2/materials/{id}/{version}` создаёт новую версию с полями `kind?`, `title?`, `mediaType?`, `text?`, `geoJson?`, `clearGeoJson?`, `sha256?` и требует `If-Match`.

### Старт исследования

`mode=empty` создаёт исследование и первый вопрос:

```http
POST /api/v2/research/start HTTP/1.1
Host: app.geocontext.ru
Origin: https://app.geocontext.ru
Content-Type: application/json
Idempotency-Key: 0f7f3a0e-...

{
  "mode": "empty",
  "title": "Проверка охранной зоны",
  "firstQuestionText": "Какие работы запрещены?",
  "additionalFields": { "object": "участок 12" }
}
```

Ответ `201`:

```json
{
  "research": { "key": { "id": "...", "versionId": "be6c833e-e42f-4912-9b67-2c2bf59149e3" }, "type": "research", "content": { "title": "Проверка охранной зоны", "questions": [{ "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }] } },
  "questionDraft": null,
  "question": { "key": { "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }, "type": "question", "content": { "text": "Какие работы запрещены?", "materials": [] } }
}
```

Для шаблона: `{"mode":"template","template":{"id":"...","versionId":"<UUID>"},"title":"..."}`. Для копии: `{"mode":"copy","sourceResearch":{"id":"...","versionId":"<UUID>"},"title":"..."}`. Копия и шаблон создают производные вопросы/материалы с наследованием авторов и политик; запуски и отчёты не копируются.

### Добавление вопроса и привязка материалов

```http
POST /api/v2/research/{researchId}/{version}/questions HTTP/1.1
If-Match: "etag-исследования"
Idempotency-Key: 3c8e...
Content-Type: application/json

{
  "text": "Какие сроки согласования?",
  "materials": [{ "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }],
  "statements": [{
    "id": "...",
    "versionId": "<UUID>",
    "title": "Запрет земляных работ",
    "text": "Краткий контекст",
    "researchLinks": [{ "research": { "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }, "title": "..." }]
  }]
}
```

Ответ `201`: `{research, question}`, оба — новые версии. Для привязки материала к существующему вопросу используйте `POST /api/v2/questions/{id}/{version}/materials` с `If-Match` вопроса, затем обновите ссылку исследования на новую версию вопроса через `PUT /api/v2/research/{id}/{version}`.

## Запуск, отчёт, история и расхождение

| Метод и путь | Назначение | Примечания |
|---|---|---|
| `POST /api/v2/research/{id}/{version}/runs` | Запустить исследование текущим агентом | `Idempotency-Key`; условия: непустое название, есть вопросы, у всех вопросов есть текст и материал или утверждение-контекст |
| `GET /api/v2/research/{id}/runs` | История запусков от новых к старым | `cursor`, `limit`; элемент содержит `run`, `state`, `startedAt`, `completedAt`, `research`, `executorDid`, `report`, `failure` |
| `GET /api/v2/research/{id}/divergence` | Расхождение текущей версии с последним запуском | `hasRuns`, `currentResearch`, `lastRun`, `diverged`, `changes` |
| `GET /api/v2/runs/{id}/{version}` | Чтение версии запуска | `ObjectView` типа `run` |
| `GET /api/v2/reports/{id}/{version}` | Отчёт и сводка | `{report, summary}`; требуется доступ к отчёту, запуску, исследованию, вопросам и материалам доказательств |

Ответ запуска `201`:

```json
{
  "run": { "key": { "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }, "type": "run", "content": { "state": "succeeded", "research": {}, "report": { "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" } } },
  "report": { "key": { "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }, "type": "report", "content": { "answers": [] } }
}
```

При сбое запуск подписывается в состоянии `failed` с `failure` и `report = null`; старые отчёты не меняются. Ответы отчёта имеют статусы `answered`, `partial`, `insufficient_data`, `no_answer`, `failed`; `confidence` — от `0` до `1`; `confidenceExplanation` обязателен.

## Утверждения

| Метод и путь | Назначение | Примечания |
|---|---|---|
| `GET /api/v2/statements` | Доступные последние версии утверждений | `q`, `scope=accessible\|own\|counterparties`, `cursor`, `limit` |
| `POST /api/v2/statements` | Принять утверждение или новую версию | `Idempotency-Key`, `201` с `ObjectView` |
| `GET /api/v2/statements/{id}/{version}` | Прочитать версию утверждения | |

Тело создания:

```json
{
  "title": "Земляные работы запрещены",
  "text": "В границах охранной зоны запрещены земляные работы.",
  "results": [
    {
      "result": { "id": "11111111-1111-1111-1111-111111111111", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" },
      "question": { "id": "22222222-2222-2222-2222-222222222222", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" },
      "run": { "id": "33333333-3333-3333-3333-333333333333", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" },
      "research": { "id": "44444444-4444-4444-4444-444444444444", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }
    }
  ]
}
```

`result` — адрес версии отчёта, содержащей ответ на выбранный вопрос `question`. Поля `run` и `research` необязательны, но если переданы, должны совпадать с запуском и исследованием отчёта. Для новой версии добавьте `"basedOn": {"id":"...","versionId":"<UUID>"}` и, при необходимости, `policy`. Сервер проверяет `view + use` оснований, собирает снимок результатов с раздельными политиками и подписывает версию. Утверждение можно передавать в `statements` вопроса только как лёгкий контекст (`id`, `versionId`, `title`, `text`, `researchLinks`).

## Объекты, черновики и соавторство

| Метод и путь | Назначение | Примечания |
|---|---|---|
| `POST /api/v2/objects` | Создать объект расширяемого вида | `{type, content, policy?, inheritFrom?, derivedFrom?, links?}`, `Idempotency-Key` |
| `GET /api/v2/objects/{id}/{version}` | Прочитать объект любого вида | `ObjectView` или `404` |
| `POST /api/v2/objects/{id}/{version}/coauthor` | Явная подпись соавтора | `If-Match`; создаёт новую версию с тем же содержимым и ролью `coauthor` |
| `POST /api/v2/drafts` | Создать черновик | `{type: research\|question\|material\|template, content, policy?, inheritFrom?, derivedFrom?}`, `Idempotency-Key` |
| `GET /api/v2/drafts/{id}` | Прочитать черновик | `DraftView`, `ETag` |
| `PATCH /api/v2/drafts/{id}` | Изменить черновик | `{content?, policy?}`, `If-Match` |
| `DELETE /api/v2/drafts/{id}` | Удалить черновик | `If-Match`, `204` |
| `POST /api/v2/drafts/{id}/sign` | Первая подпись черновика | `Idempotency-Key`; создаёт версию 1 с ролью `author` |

## Контрагенты

| Метод и путь | Назначение |
|---|---|
| `GET /api/v2/counterparties` | Список связей (`cursor`, `limit`, `includeRevoked`) |
| `POST /api/v2/counterparties` | Установить связь `{did}`, `201` |
| `DELETE /api/v2/counterparties/{did}` | Разорвать связь, `200` |

При разрыве связи новые объекты контрагента перестают обнаруживаться, но уже использованные версии в собственных подписанных объектах остаются доступны по политике.

## Документы и RAG

Маршруты требуют сессию и `Origin` для изменяющих методов. При отключённом RAG загрузка и чтение документов работают, а поиск и запуск возвращают `503`.

| Метод и путь | Назначение | Ответ |
|---|---|---|
| `GET /api/documents` | Последние версии документов владельца и состояние индексации | `200`, `401` |
| `POST /api/documents` | `multipart/form-data`: `file`, необязательный `previous` (JSON `{id,version}`) или `previousId`+`previousVersion` | `202`, `401`, `413`, `422` |
| `GET /api/documents/{id}/{version}` | Метаданные и состояние; активное задание опрашивается в RAG | `200`, `401`, `404` |
| `GET /api/documents/{id}/{version}/content` | Оригинал файла | `200`, `401`, `404` |
| `POST /api/documents/{id}/{version}/index` | Повторная индексация | `200`, `401`, `404`, `422`, `503` |
| `DELETE /api/documents/{id}/{version}/index` | Исключить версию из активного поиска | `200`, `401`, `403`, `404`, `503` |
| `POST /api/rag/search` | Поиск по документам/контексту: `{query, context?, documents?, topK?, rerank?}` | `200 {hits,indexVersion,rerankerUsed,warning}` |
| `POST /api/rag/document-runs` | Вопрос по версии документа: `{document:{id,version}, question, mode?, topK?}`; `mode=fast\|quality\|russian` | `200` отчёт или сохранённый сбой |
| `GET /api/rag/runs/{id}/{version}` | Сохранённый отчёт по RAG-запуску | `200`, `401`, `404` |
| `POST /api/rag/runs` | Поток NDJSON: `sources`, `token`, `done {run,result,citations}`, `error {run,code,message}`; тело `{problem,context,mode?,topK?}` | `200`, `401`, `422` |

Состояния индексации: `pending`, `queued`, `ingesting`, `indexed`, `error`, `excluded`.

## Личный кабинет и управление узлом

| Метод и путь | Назначение | Доступ |
|---|---|---|
| `GET /api/v2/me/stats?period=7d\|30d\|all&timezone=Europe/Moscow` | Личная статистика по исследованиям, материалам, запускам, отчётам, активности и ошибкам | Все агенты |
| `GET /api/v2/node` | Состояние API, SQLite, RAG, моделей, хранилища, ключа LLM, каталогов сервисов | Владелец |
| `GET /api/v2/node/models` | Готовность моделей эмбеддингов, реранкера и внешней генерации без секретов | Владелец |
| `GET /api/v2/node/rag` | Настройки RAG `{version, enabled, searchMode, topK, threshold, chunkSize, chunkOverlap, embeddingModel, generationModel, provider, monthlyLimit, onLimit}` | Владелец |
| `PUT /api/v2/node/rag` | Сохранить настройки RAG; при конфликте `version` — `409`, ошибки полей — `422 fieldErrors`, возвращается `reindexRequired` | Владелец |
| `GET /api/v2/node/operations` | Каталог операций; доступные и `not_connected` | Владелец |
| `GET /api/v2/operations` | Журнал операций `{items,nextCursor}` | Владелец |
| `POST /api/v2/operations` | Запуск операций — `503 not_connected` в текущей версии | Владелец |
| `GET /api/v2/operations/{id}` | Чтение операции — `404` в текущей версии | Владелец |
| `PUT /api/v2/node/llm/key` | Сохранить write-only ключ внешнего LLM: `{provider, model?, apiKey}`, `Idempotency-Key` | Владелец |
| `DELETE /api/v2/node/llm/key` | Удалить ключ, `204` | Владелец |
| `GET /api/v2/agents` | Реестр: `{ownerDid, items:[{name,url,did,source,addedAt,isOwner,legacyV1}], requests, autoTrust}` | Владелец |
| `POST /api/v2/agents` | Добавить/подтвердить агента `{name?, url, did?}`; при недоступном агенте `422 did_unresolved` | Владелец |
| `POST /api/v2/agents/remove` | Удалить добавленного агента `{url}`; сессии этого DID сразу теряют доступ | Владелец |
| `POST /api/v2/agents/requests/dismiss` | Скрыть заявку `{url}` | Владелец |
| `POST /api/v2/agents/settings` | `{"autoTrust": true\|false}` | Владелец |
| `POST /api/v2/demo/seed` | Явно создать синтетический набор для текущего DID | Все агенты |

Владелец определяется DID из `OwnerDid`. В публичном режиме для доверенного агента на `/api/v2/node*`, `/api/v2/agents*`, `/api/v2/operations*` возвращается `403 owner_required`. Поля `viewNode`, `manageNode`, `manageRag`, `manageKeys` в `GET /api/v1/session` соответствуют правам владельца.

Пример `GET /api/v2/node/models`:

```json
{
  "checkedAt": "2026-12-24T12:00:00Z",
  "status": "ok",
  "embedding": {
    "role": "embedding",
    "model": "bge-m3",
    "ready": true,
    "active": true,
    "dimensions": 1024,
    "source": "local"
  },
  "reranker": {
    "role": "reranker",
    "model": "bge-reranker-v2-m3",
    "ready": true,
    "active": true,
    "dimensions": null,
    "source": "local"
  },
  "generation": {
    "provider": "local",
    "model": "qwen3:4b",
    "external": false,
    "keyConfigured": false
  }
}
```

## Пример обработки ошибок и ETag

```ts
const response = await fetch(`/api/v2/research/${id}/${version}`, {
  method: "PUT",
  credentials: "same-origin",
  headers: {
    "Content-Type": "application/json",
    "If-Match": currentEtag
  },
  body: JSON.stringify({ title: nextTitle })
});

if (response.status === 412) {
  // Покажите предупреждение и перечитайте актуальную версию с сервера.
} else if (!response.ok) {
  const problem = await response.json();
  if (response.status === 422) showFieldErrors(problem.fieldErrors ?? {});
  else showError(problem.detail ?? "Ошибка запроса", problem.correlationId);
} else {
  const updated = await response.json();
  const nextEtag = response.headers.get("ETag") ?? updated.etag;
  // Используйте nextEtag для следующего изменения.
}
```

## Машиночитаемые контракты

- [OpenAPI сервисной основы v2](service-foundations.openapi.json)
- [JSON Schema содержимого запуска](schemas/foundation-run.schema.json)
- [JSON Schema содержимого отчёта](schemas/foundation-report.schema.json)
- [JSON Schema содержимого утверждения](schemas/foundation-statement.schema.json)

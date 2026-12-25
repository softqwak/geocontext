# Модель данных

## Адресация и версии

Любой информационный объект адресуется парой:

```json
{ "id": "f98384f4-dfb8-440b-aa0b-928ccdb95c20", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }
```

- `id` — UUID объекта.
- `versionId` — UUID версии. Старые адреса содержат числовое поле `version`.
- `createdAt` фиксирует создание версии, `knownAt` — первое принятие этим узлом. Для старых версий время принятия неизвестно.
- Подписанная версия неизменяема. Любое изменение создаёт версию с тем же `id` и новым `versionId`.
- Ссылки в содержимом всегда точные: `{id, versionId}`. Получение «последней версии» не является заменой точной ссылке.
- Заголовок `ETag` и поле `etag` содержат сильный идентификатор версии; изменения требуют `If-Match`.

## Оболочка подписанного объекта (`ObjectView`)

Все виды объектов возвращаются в единой оболочке:

```json
{
  "key": { "id": "11111111-1111-1111-1111-111111111111", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" },
  "type": "research",
  "status": "signed",
  "homeDid": "did:cybercore:...",
  "content": { "title": "Проверка охранной зоны", "questions": [] },
  "policy": {
    "id": "policy-id",
    "version": 1,
    "permissions": { "view": true, "use": true, "derive": false, "supplement": false },
    "authorDid": "did:cybercore:...",
    "origin": { "kind": "author_default", "from": null },
    "fixed": true,
    "fixedAt": "2026-12-24T12:00:00Z"
  },
  "rights": {
    "permissions": { "view": true, "use": true, "derive": false, "supplement": false },
    "basis": "author"
  },
  "authors": [
    {
      "did": "did:cybercore:...",
      "role": "author",
      "since": "2026-12-24T12:00:00Z",
      "firstVersion": "935ca6f5-2428-4efb-925c-16f24770784b",
      "origin": "signature",
      "from": null
    }
  ],
  "editorDid": null,
  "signatures": [
    {
      "signerDid": "did:cybercore:...",
      "role": "author",
      "signedAt": "2026-12-24T12:00:00Z",
      "algorithm": "ES256",
      "keyId": "did:cybercore:...",
      "scheme": "session-attested",
      "payloadHash": "0123456789abcdef...",
      "signature": "<Base64>",
      "verified": true
    }
  ],
  "createdAt": "2026-12-24T12:00:00Z",
  "updatedAt": "2026-12-24T12:00:00Z",
  "previous": null,
  "derivedFrom": null,
  "links": [{ "id": "22222222-2222-2222-2222-222222222222", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }],
  "etag": "\"hash\""
}
```

Поля:

| Поле | Значение |
|---|---|
| `key` | Точный адрес `{id, versionId}` |
| `type` | `research`, `question`, `material`, `template`, `run`, `report`, `statement` |
| `status` | `signed` для подписанных версий |
| `homeDid` | DID узла/агента, в хранилище которого создан объект |
| `content` | Содержимое вида; формат зависит от `type` |
| `policy` | Матрица прав и происхождение политики |
| `rights` | Действующие права текущего агента и основание `author` или `policy` |
| `authors` | Авторы и соавторы с DID, ролью, временем и происхождением `signature` или `inherited` |
| `editorDid` | DID редактора текущей версии, если она создана редактированием |
| `signatures` | Подписи версии с результатом проверки `verified` |
| `previous` | Предыдущая версия того же `id` или `null` |
| `derivedFrom` | Исходная версия для копии/производного объекта или `null` |
| `links` | Извлечённые ссылки на версии других объектов |
| `summary` | У отчёта — сводка по вопросам |

## Виды объектов

### `research`

```json
{
  "title": "Проверка охранной зоны",
  "questions": [{ "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }],
  "additionalFields": { "customer": "..." }
}
```

- В новой версии исследования или шаблона `questions` содержит одну точную ссылку. Старые списки доступны для чтения.
- `additionalFields` — необязательные данные формы, не влияющие на условия запуска.
- У исследования нет общей темы, цели или общего набора материалов: материалы принадлежат вопросам.

### `question`

```json
{
  "text": "Какие работы запрещены в границах зоны?",
  "materials": [{ "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }],
  "statements": [
    {
      "id": "...",
      "versionId": "935ca6f5-2428-4efb-925c-16f24770784b",
      "title": "Запрет земляных работ",
      "text": "Краткий переносимый контекст утверждения",
      "researchLinks": [{ "research": { "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }, "title": "..." }]
    }
  ]
}
```

- `materials` — точные версии материалов, привязанных к вопросу.
- `statements` — лёгкие контексты утверждений: заголовок, текст и ссылки на исследования; результаты и доказательства оснований не копируются.
- Для запуска вопрос должен иметь текст и хотя бы один материал или утверждение-контекст.

### `material`

```json
{
  "kind": "document",
  "title": "Регламент.pdf",
  "mediaType": "text/plain",
  "text": "Текст документа...",
  "geoJson": null,
  "sha256": "0123456789abcdef..."
}
```

- `kind`: `document` или `geojson`.
- `text` используется для документов, `geoJson` — для пространственных слоёв.
- `sha256` — SHA-256 оригинала в шестнадцатеричном виде, если материал связан с файлом.

### `template`

```json
{
  "title": "Шаблон проверки зоны",
  "questions": [{ "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }]
}
```

Шаблон хранит производные вопросы и материалы с унаследованными авторами и политиками. Запуски и отчёты в шаблон не входят.

### `run`

Снимок запуска фиксирует:

- исследование `{research, researchTitle, researchAuthors, researchPolicy}`;
- упорядоченные вопросы с текстом, авторами, политикой, привязанными материалами и утверждениями-контекстами;
- снимки материалов `{material, title, kind, authors, policy, payloadHash}`;
- `executorDid`, `state` (`queued`, `running`, `succeeded`, `failed`), `startedAt`, `completedAt`, `failure`, `report`.

Формальная схема: [foundation-run.schema.json](schemas/foundation-run.schema.json).

### `report`

Отчёт содержит массив `answers` по вопросам:

- `question`, `position`, `questionText`, `authors`;
- `status`: `answered`, `partial`, `insufficient_data`, `no_answer`, `failed`;
- `confidence` — число от `0` до `1`;
- `confidenceExplanation` — обязательное непустое пояснение;
- `answer` — текст ответа; для `answered`/`partial` обязан быть непустым;
- `evidence` — массив доказательств `{fragment, material, materialTitle, materialKind, materialAuthorDid, materialAuthors, materialSignature}`;
- необязательный `model`: `{provider, model, promptVersion, messages, response, usage, latencyMs}`.

Каждое доказательство обязано ссылаться на материал из снимка соответствующего вопроса. Формальная схема: [foundation-report.schema.json](schemas/foundation-report.schema.json).

Для отчёта `GET /api/v2/reports/{id}/{version}` возвращает `{report, summary}`:

```json
{
  "report": { "key": { "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b" }, "type": "report", "content": { "answers": [] } },
  "summary": {
    "questionCount": 1,
    "answeredCount": 1,
    "averageConfidence": 0.86,
    "evidenceCount": 2,
    "statusCounts": { "answered": 1 }
  }
}
```

### `statement`

```json
{
  "title": "Земляные работы запрещены",
  "text": "В границах охранной зоны запрещены земляные работы.",
  "results": [
    {
      "research": { "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b", "title": "...", "policy": {} },
      "question": { "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b", "text": "...", "authors": [] },
      "run": { "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b", "number": 1, "startedAt": "...", "executorDid": "..." },
      "result": { "id": "...", "versionId": "935ca6f5-2428-4efb-925c-16f24770784b", "createdAt": "...", "executorDid": "..." },
      "status": "answered",
      "confidence": 0.86,
      "confidenceExplanation": "...",
      "answer": "...",
      "evidence": [],
      "model": null
    }
  ]
}
```

- Содержание утверждения неизменно.
- Сервер сам собирает `results` из доступных результатов по ссылкам, переданным при создании.
- Обновление выполняется новой версией с `basedOn` и ролью `editor`; версия без `basedOn` создаётся как новая с ролью `author`.
- Устаревание не переписывает утверждение: клиент сравнивает версии исследований в `results` с текущими доступными версиями.
- Формальная схема: [foundation-statement.schema.json](schemas/foundation-statement.schema.json).

## Права и политики

Базовые права:

| Право | Что разрешает |
|---|---|
| `view` | Видеть объект в списках, поиске, окружении и по прямой ссылке |
| `use` | Использовать версию в вопросах, запусках, отчётах и окружении |
| `derive` | Создавать производный объект или шаблон с наследованием политики и авторов |
| `supplement` | Создавать новые версии, изменять объект, привязывать материалы, заменять вопрос и становиться соавтором |

Правила:

- Для собственного объекта (`homeDid == DID` текущего агента) действуют полные базовые права автора.
- Для чужого объекта права определяют его политика и наличие активной связи с контрагентом.
- Без `view` объект скрыт (`404`), не попадает в списки, поиск, окружение и счётчики.
- Без `use` объект виден, но не привязывается к вопросу и не используется в запуске.
- Без `derive` нельзя копировать объект или создавать шаблон из чужого исследования.
- Без `supplement` нельзя менять объект, добавлять вопрос, привязывать материал и подписывать соавторство.
- Политика фиксируется первой подписью и далее не меняется.
- Новая политика вопроса по умолчанию наследует политику исследования; производный объект наследует политику исходного.
- `GET/PUT /api/v2/me/policy` меняет политику только для новых корневых объектов; существующие объекты сохраняют матрицы.
- Права возвращаются в `rights.permissions`, основание — `rights.basis`.

## Авторство и подписи

- DID имеет формат `did:cybercore:<base64url(SPKI P-256)>`.
- Подпись: ECDSA P-256, SHA-256, формат P1363, Base64.
- Роли подписи: `author`, `coauthor`, `editor`.
- Схемы: `did:cybercore` (подпись ключом агента) и `session-attested` (подпись ключом узла для DID, прошедшего проверенный сеанс). Схема видна в `signatures[].scheme`.
- `verified` отражает повторную проверку подписи при чтении.
- Соавторство оформляется только отдельным явным запросом `POST /api/v2/objects/{id}/{version}/coauthor`; обычное редактирование добавляет `editorDid`, но не новых авторов.

## Черновики

Черновик не является версией подписанного объекта:

```json
{
  "id": "33333333-3333-3333-3333-333333333333",
  "type": "research",
  "status": "draft",
  "creatorDid": "did:cybercore:...",
  "content": {},
  "policy": {},
  "rights": {},
  "createdAt": "...",
  "updatedAt": "...",
  "derivedFrom": null,
  "etag": "\"hash\""
}
```

- `POST /api/v2/drafts` создаёт черновик (`research`, `question`, `material`, `template`).
- `PATCH /api/v2/drafts/{id}` меняет содержимое/политику только создателя и требует `If-Match`.
- `DELETE /api/v2/drafts/{id}` удаляет черновик.
- `POST /api/v2/drafts/{id}/sign` создаёт версию 1 с ролью `author` и фиксирует политику.
- Черновик нельзя вставить в подписанное исследование, шаблон, запуск или отчёт.

## Идемпотентность и конкурентность

- Создающие и запускающие операции требуют заголовок `Idempotency-Key` (непустая строка до 200 символов).
- Повтор с тем же ключом и тем же телом возвращает сохранённый результат и `Idempotency-Replayed: true`; другое тело с тем же ключом даёт `409 conflict`.
- Изменение подписанного объекта требует `If-Match` с актуальным `ETag`. Несовпадение — `412 version_conflict`.
- Все ошибки API имеют формат `application/problem+json`:

```json
{
  "type": "urn:geocontext:problem:validation_failed",
  "title": "validation_failed",
  "status": 422,
  "code": "validation_failed",
  "detail": "Проверьте поля запроса.",
  "correlationId": "...",
  "fieldErrors": { "title": "title_required" }
}
```

## Контрагенты и окружение

- Связь с контрагентом устанавливается `POST /api/v2/counterparties` с `{"did":"did:cybercore:..."}` и разрывается `DELETE /api/v2/counterparties/{did}`.
- `GET /api/v2/counterparties?includeRevoked=false` возвращает связи.
- `GET /api/v2/environment` возвращает только объекты активных контрагентов, разрешённые к `view` и `use`.
- После разрыва связи новые объекты контрагента исчезают из поиска и окружения, но уже использованные в собственных подписанных объектах версии остаются доступны по политике.

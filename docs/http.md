# HTTP API 0.2

Таблица относится к локальному режиму. В публичной поставке Caddy разрешает только GET и HEAD для / и /site.css. Остальные маршруты закрыты, включая /health. Общий лимит приложения составляет 120 запросов за 10 секунд, при превышении возвращается 429. В локальном режиме 1024 активные попытки блокируют новый POST /auth/start с кодом 429 до освобождения места.

Базовый адрес — https://geocontext.localhost. POST требует Origin этого сайта. Тела запросов с полями передаются как JSON. Клиент хранит cookie автоматически. Время истечения сессии передаётся в секундах Unix.

| Метод и путь | Успех | Отказ |
|---|---|---|
| GET / | 302 к форме | — |
| GET /auth/login | 200 форма выбора, 302 в кабинет при активной сессии | — |
| POST /auth/start | 200, поле url и cookie попытки | 422 для неподходящего HTTPS-адреса |
| GET /auth/callback | 200, сценарий обмена | При ошибке доступен повторный вход |
| POST /api/geocontext/viewer/session | 204, cookie сессии | 401 при отказе проверки или повторе |
| GET /workspace | 200 личный кабинет | 302 к форме |
| GET /workspace/new и /workspace/example | 200 форма исследования и учебный пример | 302 к форме |
| GET /workspace/search | 200 поиск по объектам владельца с локальной фильтрацией | 302 к форме |
| GET /workspace/{area} | 200 каталог research, problem, context, data, run, results или claim | 302 к форме, 404 для неизвестного раздела |
| GET /history | 200 история входов и выходов | 302 к форме |
| GET /settings | 200 настройки отображения и DID | 302 к форме |
| GET /api/auth/me | 200, subject, serviceDid и expires | 401 |
| GET /api/auth/history | 200, массив time в UTC и action (SignedIn или SignedOut) | 401 |
| POST /api/auth/logout | 204, удаление cookie и отзыв сессии | — |
| GET /health | 200 при подключении к обеим базам | 503 |

Для начала передайте объект `{"agent":"https://agent1.localhost"}`. Браузер следует по url к агенту. При возврате значение state берётся из строки запроса, assertion декодируется из фрагмента URL. Обмен принимает объект с полями state и assertion. Вложенное утверждение содержит agentDid, timestamp, nonce, signature и payload. См. [протокол](architecture.md).

История возвращает до 50 действий от новых к старым. Фильтр по чужому DID не предусмотрен. Неверный Origin даёт 403, некорректный JSON — 400. При внутренней ошибке клиент получает 500 и correlationId для диагностики.

## Исследования на локальном стенде

При открытии кабинета недостающие учебные наборы владельца добавляются в одной транзакции. Прежние адреса сохраняются. У учебных версий поле `example: true`, код `lesson` равен `route` для маяка, `sensor` для реки и null для исходного примера с парком. Запросы к API сами по себе не создают примеры.

Используется та же сессия. Без неё запросы получают 401. Владелец определяется сервером. Лимит тела запроса составляет 16 КиБ.

| Метод и путь | Ответ |
|---|---|
| GET /api/research | 200 и массив всех доступных версий в порядке записи |
| GET /api/research/{id}/{version} | 200 и снимок либо 404 для чужой или отсутствующей версии |
| POST /api/research | 201 и массив новых снимков, Location последнего. При нарушении инвариантов или недоступной ссылке 422 |

Пример для консоли браузера после входа на [стенд](research.md). Сохраняет синтетические записи. У каждого снимка key содержит id и version.

```js
async function save(kind, text, fields = {}) {
    const response = await fetch('/api/research', {
        method: 'POST', headers: {'Content-Type':'application/json'},
        body: JSON.stringify({kind, text, ...fields})
    });
    if (!response.ok) throw Error(String(response.status));
    return response.json();
}
const [data] = await save('data', 'А [0,5], Б [3,7]');
const [task] = await save('problem', 'Есть ли общая часть?');
const [scope] = await save('context', 'Пример', {links:[data.key]});
const question = {problem:task.key, context:scope.key};
const setup = {question, method:'Вручную', methodVersion:'1', parameters:'Замкнутые'};
const [run, result] = await save('run', '[3,5]', setup);
const [claim] = await save('claim', 'Пересекаются', {links:[result.key]});
const [updated] = await save('data', 'А [0,2], Б [3,7]', {previous:data.key});
const read = async key => (await fetch(`/api/research/${key.id}/${key.version}`)).json();
await read(claim.links[0]);
await read(run.execution.inputs[0]); // исходная версия
```

Для технического сбоя передайте `save('run', null, {...setup, failure:'Ошибка чтения'})`. Ответ содержит только запуск. При успехе links у запуска в запросе превращают ответ в утверждение с указанными основаниями. У обычного утверждения links обязательны и содержат только результаты. Вложение контекста задаётся через links с адресами контекстов.

Для составного исследования используйте `save('group', 'Общая цель', {question, links:[run.key]})`. При расширении укажите previous последней версии группы и полный состав с прежними детьми. Для новой редакции задачи, материала, контекста или самостоятельного утверждения также укажите previous и полное новое содержание. Запуск и его результат не редактируются.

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
| POST /api/rag/runs | 200, поток NDJSON: `sources`, `token`, `done {run, result, citations}` или `error {run, code, message}`; тело `{problem, context, mode?, topK?}` | 401, 422 |

RAG-запуск сохраняется как запуск с методом `rag` и версией `1`, параметрами `mode/topK/model/indexVersion/promptVersion` и результатом с массивом `citations`. Каждый `[n]` в тексте обязан иметь цитату, а каждая цитата — указывать на версию документа из контекста. При ошибке проверки, недоступности RAG или разрыве соединения сохраняется запуск с `failure` без результата. Подробности — [ADR 0013](adr/0013-rag-dotnet-implementation.md).

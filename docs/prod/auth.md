# Вход и сессия

## Общая схема

1. SPA открывает `/login`, получает список доступных агентов `GET /api/v1/session/agents` и предлагает выбрать агента или ввести HTTPS-origin агента Cybercore.
2. SPA вызывает `POST /auth/start` с телом `{"agent":"https://..."}` и точным `Origin`.
3. Сервер создаёт попытку входа на 5 минут, устанавливает HttpOnly cookie `__Host-attempt` и возвращает `{"url":"..."}` — ссылку запуска у агента.
4. Браузер переходит по `url`. Агент проверяет подпись запроса, показывает экран согласия и после разрешения возвращает браузер на `https://app.geocontext.ru/auth/callback#a=<base64url(JSON)>`.
5. SPA на `/auth/callback` удаляет фрагмент из адресной строки, извлекает `state` и `assertion`, отправляет их в `POST /api/geocontext/viewer/session` с `credentials: "same-origin"`.
6. Сервер проверяет подпись и привязки, погашает попытку, удаляет `__Host-attempt` и устанавливает cookie сессии `__Host-geo` на время `SessionTtlSeconds` (по умолчанию 1800 секунд).
7. SPA запрашивает `GET /api/v1/session` и `GET /api/auth/me`, строит интерфейс и переходит в кабинет.

## Маршруты входа

| Метод и путь | Назначение | Успех | Ошибки |
|---|---|---|---|
| `GET /api/v1/session/agents` | Список настроенных и добавленных агентов | `200 {items:[{name,url}]}` | — |
| `GET /api/v1/session/login?agent=...` | Без `agent` — HTML-страница выбора; с `agent` — редирект на запуск у агента | HTML или `302` | `400` для недопустимого адреса |
| `POST /auth/start` | Начать вход и получить ссылку агента | `200 {url}` + `Set-Cookie: __Host-attempt` | `422 invalid_agent`, `429 rate_limited` |
| `POST /api/geocontext/viewer/session` | Обменять утверждение на сессию | `204` + `Set-Cookie: __Host-geo` | `400` для некорректного JSON, `401` при отказе или повторе, `403` при чужом Origin, `429` |
| `GET /api/v1/session` | Проверить сессию и capabilities | `200` | `401` |
| `GET /api/auth/me` | DID, имя, срок и DID сервиса | `200 {subject,name,expires,serviceDid}` | `401` |
| `DELETE /api/v1/session` | Выход, отзыв тикета и удаление cookie | `204` | — |
| `POST /api/auth/logout` | Альтернативный выход | `204` | — |

Допустимый адрес агента — только HTTPS-origin без пути, параметров, фрагмента и учётных данных. В production войти можно только через агента из доверенного реестра или через заявку, подтверждённую владельцем.

## Формат утверждения

Новые агенты используют строгий JSON-конверт `VIEWER-ASSERTION/2`:

```json
{
  "version": 2,
  "agentDid": "did:cybercore:...",
  "timestamp": 1766400001,
  "nonce": "fedcba9876543210fedcba9876543210",
  "signature": "<Base64 P1363>",
  "payload": "<Base64 канонического тела>"
}
```

Внутри `payload` (UTF-8, строки через LF) находятся, в частности, `aud`, `serviceDid`, `subject`, `agentDid`, `callback`, `state`, `challenge`, `exchangePath`, `requestHash`, `expires`. Сервер проверяет подпись P-256/SHA-256 по DID агента, точный callback `https://app.geocontext.ru/auth/callback`, путь обмена `/api/geocontext/viewer/session`, совпадение `subject == agentDid`, `principalPresent=true`, `principalType=person`, срок и отсутствие повторов.

Для явно подтверждённых legacy-агентов сервер может принять совместимый конверт `VIEWER-ASSERTION/1`; SPA не должен сам выбирать версию протокола — он лишь передаёт полученный объект `assertion` без изменений.

## Реализация callback в SPA

```ts
// /auth/callback
const hash = window.location.hash; // "#a=<base64url(JSON)>"
const queryState = new URLSearchParams(window.location.search).get("state");

// Сначала убираем фрагмент из адресной строки и не пишем его в логи.
window.history.replaceState(null, "", "/auth/callback" + window.location.search);

function base64UrlToBytes(value: string): Uint8Array {
  const normalized = value.replace(/-/g, "+").replace(/_/g, "/");
  const padded = normalized.padEnd(Math.ceil(normalized.length / 4) * 4, "=");
  return Uint8Array.from(atob(padded), c => c.charCodeAt(0));
}

if (!hash.startsWith("#a=")) {
  throw new Error("missing_assertion");
}

const assertion = JSON.parse(new TextDecoder().decode(base64UrlToBytes(hash.slice(3))));

let state = queryState;
if (!state && typeof assertion.payload === "string") {
  const payload = new TextDecoder().decode(base64UrlToBytes(assertion.payload));
  state = payload.split("\n").find(line => line.startsWith("state="))?.slice("state=".length) ?? null;
}
if (!state) throw new Error("missing_state");

const response = await fetch("/api/geocontext/viewer/session", {
  method: "POST",
  credentials: "same-origin",
  headers: { "Content-Type": "application/json" },
  body: JSON.stringify({ state, assertion })
});

if (response.status !== 204) throw new Error("login_rejected");
window.location.replace("/");
```

Важно: `assertion` отправляется как JSON-объект (не как строка), `state` — строка. Не добавляйте ручной `Origin` в браузерный `fetch`: браузер сформирует его сам. Не сохраняйте фрагмент `#a=` в истории, аналитике или журналах.

## Проверка сессии при старте приложения

```http
GET /api/v1/session HTTP/1.1
Host: app.geocontext.ru
Cookie: __Host-geo=...
```

Пример ответа:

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

- `401` — сессии нет или она истекла: очистите пользовательское состояние и откройте `/login`.
- `200` с `capabilities.manageNode=false` — доверенный агент без прав владельца: скрывайте управляющие разделы.
- `GET /api/auth/me` возвращает `subject`, `name`, `expires` (Unix-секунды) и `serviceDid`.

## Выход

```http
DELETE /api/v1/session HTTP/1.1
Host: app.geocontext.ru
Origin: https://app.geocontext.ru
Cookie: __Host-geo=...
```

Ответ `204`. Альтернативно `POST /api/auth/logout` с пустым JSON-телом и тем же `Origin`. После выхода сервер отзывает тикет в базе и удаляет cookie `__Host-geo` и `__Host-attempt`.

## Типичные ошибки входа

| Ситуация | Ответ | Что показать пользователю |
|---|---|---|
| Некорректный адрес агента | `422 invalid_agent` | Адрес должен быть HTTPS-origin без пути и параметров |
| Агент не подтверждён | `400/422` с кодом причины | Заявка отправлена владельцу или включите подтверждение у владельца |
| Истекла попытка или утверждение | `401` | Начните вход заново, попытка действует 5 минут |
| Повторный обмен тем же утверждением | `401` | Вернитесь на `/login`, не повторяйте запрос автоматически |
| Чужой Origin | `403` | Откройте кабинет по адресу `https://app.geocontext.ru` |
| Слишком много попыток | `429` | Попросите повторить позже |
| Агент недоступен при добавлении | `422 did_unresolved` | Проверьте адрес и доступность агента |

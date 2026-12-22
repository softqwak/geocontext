# VIEWER-ASSERTION/2 — проводной формат и байтовые векторы

Статус: зафиксировано для реализации в GeoContext и cybercore-agent. Общее описание протокола — [viewer-v2.md](viewer-v2.md), конфигурация публичного кабинета — [ADR 0025](adr/0025-public-cabinet.md).

## 1. Канонические тела

UTF-8 без BOM и завершающего LF; строки разделены LF. Подпись — ECDSA P-256/SHA-256, P1363 Base64 по строке `POST\n<путь>\n<sha256hex(исходные байты тела)>\ntimestamp\nnonce`.

Запрос запуска (подписывает сервис):

```text
VIEWER-REQUEST/2
purpose=viewer-launch-request/2
serviceDid=<did:cybercore:...>
agentDid=<did:cybercore:...>
callback=https://<host>/auth/callback
state=<base64url(32 random bytes), 43 chars, no padding>
challenge=<base64url(32 random bytes), 43 chars, no padding>
exchangePath=/api/geocontext/viewer/session
expires=<unix-seconds, не более timestamp+300>
```

Конверт запроса передаётся в `GET {agent}/api/viewer/v2/request?req=<base64url(JSON)>`:

```json
{"serviceDid":"did:cybercore:...","timestamp":1766400000,"nonce":"0123456789abcdef0123456789abcdef","signature":"<Base64 P1363>","payload":"<Base64 канонического тела>"}
```

Путь подписи запроса: `/api/viewer/v2/request`.

Утверждение (подписывает агент), 15 строк:

```text
VIEWER-ASSERTION/2
purpose=viewer-assertion/2
aud=<serviceDid>
serviceDid=<serviceDid>
subject=<agentDid>
agentDid=<agentDid>
callback=https://<host>/auth/callback
state=<state из запроса>
challenge=<challenge из запроса>
exchangePath=/api/geocontext/viewer/session
requestHash=<sha256hex исходных байтов payload запроса>
requestExpires=<expires из запроса>
principalPresent=true
principalType=person
expires=<unix-seconds, не более timestamp+60>
```

Конверт утверждения передаётся фрагментом `#a=<base64url(JSON)>`:

```json
{"version":2,"agentDid":"did:cybercore:...","timestamp":1766400001,"nonce":"fedcba9876543210fedcba9876543210","signature":"<Base64 P1363>","payload":"<Base64 канонического тела>"}
```

Путь подписи утверждения — `exchangePath` из запроса (`/api/geocontext/viewer/session`).

Строгие правила: JSON UTF-8 без BOM, не более 8192 байт, объект без лишних и повторяющихся полей, все поля обязательны; `version` — целое 2; `nonce` — 32 hex-символа в нижнем регистре; `signature` — канонический Base64; `payload` — канонический Base64; `state`/`challenge` — ровно 43 символа Base64Url; `callback` — HTTPS без userinfo/query/fragment/wildcard с путём ровно `/auth/callback`. Окно часов 60 секунд, срок запроса ≤300 секунд, срок утверждения ≤60 секунд. В публичном режиме отклоняется любая метка `/1` и любой конверт без `version=2`.

## 2. Общие тестовые ключи

Ключи только для тестов и векторов; в поставку не входят.

- `serviceDid`: `did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE0d6jpuB8xF9AF97HTeKp6EfEKnr4-8d9r47ErZEfv567nEWdit7fgKMb6-6cnOfbFMX1_Y4vAemz1qe3Q6_PGg`
- `agentDid`: `did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEY0BJIx029FDxyOqNxnrO6_u2WymX2KblOxH3L81NFt0A21kVgy_42sfuF3C6glkwGeFsCSjjH5g0lO7fpXR5jg`
- PKCS#8 приватные ключи (Base64) зафиксированы в `tests/GeoContext.UnitTests/ViewerV2Tests.cs` и `tests/GeoContext.Rag.Tests/PublicCabinetTests.cs`.

## 3. Положительный вектор

Параметры: `callback=https://app.geocontext.ru/auth/callback`, `exchangePath=/api/geocontext/viewer/session`, `state=AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8`, `challenge=ICEiIyQlJicoKSorLC0uLzAxMjM0NTY3ODk6Ozw9Pj8`, запрос `timestamp=1766400000`, `nonce=0123456789abcdef0123456789abcdef`, `expires=1766400300`; утверждение `timestamp=1766400001`, `nonce=fedcba9876543210fedcba9876543210`, `expires=1766400061`.

- SHA-256 канонического тела запроса: `88a2f7f35e75504fc411d9a984faa57beec6f4565a5f62487d70688810cafa51`
- Каноническая строка подписи запроса:

```text
POST
/api/viewer/v2/request
88a2f7f35e75504fc411d9a984faa57beec6f4565a5f62487d70688810cafa51
1766400000
0123456789abcdef0123456789abcdef
```

- `payload` запроса (Base64): `VklFV0VSLVJFUVVFU1QvMgpwdXJwb3NlPXZpZXdlci1sYXVuY2gtcmVxdWVzdC8yCnNlcnZpY2VEaWQ9ZGlkOmN5YmVyY29yZTpNRmt3RXdZSEtvWkl6ajBDQVFZSUtvWkl6ajBEQVFjRFFnQUUwZDZqcHVCOHhGOUFGOTdIVGVLcDZFZkVLbnI0LThkOXI0N0VyWkVmdjU2N25FV2RpdDdmZ0tNYjYtNmNuT2ZiRk1YMV9ZNHZBZW16MXFlM1E2X1BHZwphZ2VudERpZD1kaWQ6Y3liZXJjb3JlOk1Ga3dFd1lIS29aSXpqMENBUVlJS29aSXpqMERBUWNEUWdBRVkwQkpJeDAyOUZEeHlPcU54bnJPNl91Mld5bVgyS2JsT3hIM0w4MU5GdDBBMjFrVmd5XzQyc2Z1RjNDNmdsa3dHZUZzQ1Nqakg1ZzBsTzdmcFhSNWpnCmNhbGxiYWNrPWh0dHBzOi8vYXBwLmdlb2NvbnRleHQucnUvYXV0aC9jYWxsYmFjawpzdGF0ZT1BQUVDQXdRRkJnY0lDUW9MREEwT0R4QVJFaE1VRlJZWEdCa2FHeHdkSGg4CmNoYWxsZW5nZT1JQ0VpSXlRbEppY29LU29yTEMwdUx6QXhNak0wTlRZM09EazZPenc5UGo4CmV4Y2hhbmdlUGF0aD0vYXBpL2dlb2NvbnRleHQvdmlld2VyL3Nlc3Npb24KZXhwaXJlcz0xNzY2NDAwMzAw`
- Подписанный конверт запроса (ровно эти поля в этом порядке; `signature` — P1363 Base64 от канонической строки): `{"serviceDid":"did:cybercore:MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAE0d6jpuB8xF9AF97HTeKp6EfEKnr4-8d9r47ErZEfv567nEWdit7fgKMb6-6cnOfbFMX1_Y4vAemz1qe3Q6_PGg","timestamp":1766400000,"nonce":"0123456789abcdef0123456789abcdef","signature":"qatXsQOdjyPfriaBbQNLhwgitFF16oApFEVZYLYfaGzHFbvix0SCeCMesoiKBh2yKwcjlKlPYTmMxFB2vkmJCg==","payload":"VklFV0VSLVJFUVVFU1QvMgpwdXJwb3NlPXZpZXdlci1sYXVuY2gtcmVxdWVzdC8yCnNlcnZpY2VEaWQ9ZGlkOmN5YmVyY29yZTpNRmt3RXdZSEtvWkl6ajBDQVFZSUtvWkl6ajBEQVFjRFFnQUUwZDZqcHVCOHhGOUFGOTdIVGVLcDZFZkVLbnI0LThkOXI0N0VyWkVmdjU2N25FV2RpdDdmZ0tNYjYtNmNuT2ZiRk1YMV9ZNHZBZW16MXFlM1E2X1BHZwphZ2VudERpZD1kaWQ6Y3liZXJjb3JlOk1Ga3dFd1lIS29aSXpqMENBUVlJS29aSXpqMERBUWNEUWdBRVkwQkpJeDAyOUZEeHlPcU54bnJPNl91Mld5bVgyS2JsT3hIM0w4MU5GdDBBMjFrVmd5XzQyc2Z1RjNDNmdsa3dHZUZzQ1Nqakg1ZzBsTzdmcFhSNWpnCmNhbGxiYWNrPWh0dHBzOi8vYXBwLmdlb2NvbnRleHQucnUvYXV0aC9jYWxsYmFjawpzdGF0ZT1BQUVDQXdRRkJnY0lDUW9MREEwT0R4QVJFaE1VRlJZWEdCa2FHeHdkSGg4CmNoYWxsZW5nZT1JQ0VpSXlRbEppY29LU29yTEMwdUx6QXhNak0wTlRZM09EazZPenc5UGo4CmV4Y2hhbmdlUGF0aD0vYXBpL2dlb2NvbnRleHQvdmlld2VyL3Nlc3Npb24KZXhwaXJlcz0xNzY2NDAwMzAw"}` (JSON без пробелов; подпись случайна при каждом подписании, проверяется ключом `serviceDid`).
- SHA-256 канонического тела утверждения: `772ab4a19ecaa464f0bc65233e218750cf50f7977bf523a2f94c6ac85325037c`
- Каноническая строка подписи утверждения:

```text
POST
/api/geocontext/viewer/session
772ab4a19ecaa464f0bc65233e218750cf50f7977bf523a2f94c6ac85325037c
1766400001
fedcba9876543210fedcba9876543210
```

- Полный конверт утверждения с подписью зафиксирован константой `AssertionEnvelopeJson` в `ViewerV2Tests.cs`; он успешно проходит `ViewerV2.TryVerifyAssertion` при `now=1766400001`.

## 4. Негативные векторы

Тесты `ViewerV2Tests.RejectsInvalidAssertion` и `PublicCabinetTests.PublicCabinetFlowAndNegativeCases` покрывают: чужой callback, state, challenge, DID сервиса, SHA-256 запроса, срок запроса; просроченное, слишком длинное или будущее утверждение; повреждённую подпись; лишнее поле конверта; старый `/1`; чужой DID агента; чужой браузер; повтор и параллельный обмен; просроченную попытку; неверный `Origin`; неизвестного агента; отсутствие сессии на API.

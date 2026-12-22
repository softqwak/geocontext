# Регистрация callback кабинета на агенте Cybercore

В публичном режиме Геоконтекст принимает только утверждения `VIEWER-ASSERTION/2`. Перед первым входом владелец агента должен заранее подтвердить пару «DID сервиса — точный callback» в реестре доверенных клиентов агента (через доверенный локальный канал: UI настроек агента или защищённый JWT API). Самостоятельная регистрация сервиса по сети не предусмотрена.

Если агент установлен из архива `geocontext-distribution` профиля `standard`/`standard-ai`, собранного с `--service-did`, установщик сам регистрирует сервис из `publicService` в `manifest.json` через защищённый API локального агента (предварительно проверяя DNS callback-хоста). Владелец узла при этом добавляет адрес агента и его DID в подтверждённый список `PublicAgents` командой `python manage.py agent add ...` (см. [публикацию узла](production.md)). Повторно подтвердить запись после смены IP/DNS можно командой `python scripts/node.py register`.

1. Узнайте DID сервиса на витрине `https://geocontext.ru/` или в журнале/настройках узла. DID создаётся из ключа тома `keys` и не меняется при обновлении и откате кабинета.
2. В агенте Cybercore откройте раздел доверенных сервисов входа и добавьте запись:
   - `serviceDid` — DID узла Геоконтекст;
   - `displayName` — понятное имя, например «Геоконтекст»;
   - `callbackUrl` — `https://app.geocontext.ru/auth/callback` (только HTTPS, без userinfo, query, fragment и wildcard; путь ровно `/auth/callback`);
   - `exchangePath` — `/api/geocontext/viewer/session`.
3. Агент покажет ключ/DID сервиса, origin и разрешённые IP адреса callback-хоста. Сверьте их с DNS A-записью `app.geocontext.ru` → `188.243.152.49` и подтвердите запись явным действием. Без подтверждения запись не активна.
4. При смене IP или DNS переподтвердите запись в агенте: новые запросы с изменившимся адресом отклоняются с `callback_ip_changed` до повторного подтверждения.
5. Отзыв записи действует немедленно: новые запуски входа отклоняются, а уже выданные утверждения живут не более 60 секунд и погашаются сервисом.

## Регистрация через API агента

Тот же реестр доступен по защищённому JWT API агента. Нужны DID агента и пароль принципала; пароль передаётся только агенту и не сохраняется в репозитории.

1. Получите JWT:
   ```text
   POST https://agent.example/api/auth/login
   Content-Type: application/json

   {"did":"did:cybercore:...","password":"<пароль принципала>"}
   ```
   Ответ содержит `token`; дальнейшие запросы идут с `Authorization: Bearer <token>`.
2. Выполните предпросмотр без сохранения:
   ```text
   POST https://agent.example/api/viewer/v2/clients/preview
   Authorization: Bearer <token>
   Content-Type: application/json

   {"serviceDid":"did:cybercore:...","displayName":"Геоконтекст",
    "callbackUrl":"https://app.geocontext.ru/auth/callback",
    "exchangePath":"/api/geocontext/viewer/session","expiresAt":null,"confirmed":false}
   ```
   Ответ содержит `serviceDid`, `publicKey`, `origin`, `callbackUrl`, `exchangePath` и `confirmedIps`. Сверьте `origin` и `confirmedIps` с DNS A-записью callback-хоста.
3. Подтвердите и сохраните запись, повторив запрос на `POST https://agent.example/api/viewer/v2/clients` с тем же телом, но `"confirmed": true`. Ответ — запись со `status: "active"` и `confirmedIps`. Для точного совпадения активной записи операция идемпотентна (обновляет `confirmedAt`/`confirmedBy`); при смене callback или exchangePath прежняя запись того же сервиса отзывается автоматически.
4. Управление: `GET /api/viewer/v2/clients` — список; `POST /api/viewer/v2/clients/{id}/reconfirm` — повторно подтвердить IP после смены DNS; `POST /api/viewer/v2/clients/{id}/revoke` — отозвать запись.

Для локального alpha-агента с самоподписанным корнем используйте его корневой сертификат (например, `curl --cacert root.crt ...` или `ssl.create_default_context(cafile=...)` в Python); для постоянного агента с публичным сертификатом достаточно обычного HTTPS. Заголовок `Origin` для не-браузерного API-клиента можно не передавать; при передаче он должен совпадать с origin агента.

Проверка: откройте `https://app.geocontext.ru/login`, укажите HTTPS-origin агента и войдите. На экране согласия агент должен показать «Геоконтекст», точный callback и запрашиваемые данные (подтверждение DID агента и присутствие владельца). Пароль агента вводится только на стороне агента и на узел не передаётся. При отказе в согласии переход на callback не выполняется.

Если вход не проходит:

- «агент не подключён к узлу» — проверьте, что `PUBLIC_AGENT_URL` в `.env` узла совпадает с origin агента (без пути) и что агент добавлен в `PublicAgents`;
- «клиент не зарегистрирован» на агенте — добавьте и подтвердите запись из шага 2;
- «подтверждение отклонено или устарело» — проверьте системное время на телефоне/ПК и на сервере, повторите вход (попытка живёт 5 минут, утверждение — не более 60 секунд);
- `callback_ip_changed` — переподтвердите запись в агенте после проверки DNS.

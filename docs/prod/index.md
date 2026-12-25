---
_layout: landing
---

# Геоконтекст

<div class="start-box">
<strong>Документация production-кабинета и API</strong>
<p>Геоконтекст помогает отвечать на вопросы по документам и пространственным данным с проверяемыми ссылками на источники. Материалы, вопросы, исследования, запуски, отчёты и утверждения хранятся как подписанные версионируемые объекты с DID-авторством и управлением правами.</p>

[Руководство для фронтенда](frontend.md) · [HTTP API](api.md) · [Вход и сессия](auth.md)

</div>

[Книга Геоконтекста](book/README.md) объясняет целевую модель на примере исследования участка в охранной зоне.

## Адреса production

| Назначение | Адрес |
|---|---|
| Витрина | `https://geocontext.ru/` |
| Кабинет и API | `https://app.geocontext.ru/` |
| Документация | `https://geocontext.ru/docs/` |
| Базовый адрес API | `https://app.geocontext.ru` |
| OpenAPI сервисной основы v2 | [service-foundations.openapi.json](service-foundations.openapi.json) |

## Разделы документации

<div class="sections">
<a href="product.md"><i class="bi bi-box-seam" aria-hidden="true"></i><strong>О продукте</strong><span>Задачи пользователя, сценарии работы и состав кабинета.</span></a>
<a href="architecture.md"><i class="bi bi-diagram-3" aria-hidden="true"></i><strong>Архитектура и доверие</strong><span>Компоненты, границы доступа, роли и производственные ограничения.</span></a>
<a href="auth.md"><i class="bi bi-shield-lock" aria-hidden="true"></i><strong>Вход и сессия</strong><span>Вход через агента Cybercore, обмен утверждения и cookie сессии.</span></a>
<a href="data-model.md"><i class="bi bi-diagram-2" aria-hidden="true"></i><strong>Модель данных</strong><span>Версии, подписи, политики, черновики, запуски, отчёты и утверждения.</span></a>
<a href="api.md"><i class="bi bi-braces" aria-hidden="true"></i><strong>HTTP API</strong><span>Все production-маршруты, заголовки, ошибки, лимиты и примеры запросов.</span></a>
<a href="frontend.md"><i class="bi bi-window" aria-hidden="true"></i><strong>Руководство для фронтенда</strong><span>Карта экранов, состояния, сценарии и требования к реализации SPA.</span></a>
</div>

## Быстрая ориентация для разработчика

1. Прочитайте [модель данных](data-model.md): почти все сущности адресуются парой `{id, version}` и не изменяются после подписи.
2. Реализуйте [вход через агента](auth.md) и проверку сессии через `GET /api/v1/session` и `GET /api/auth/me`.
3. Используйте относительные запросы к `/api/v2/*` с той же origin `https://app.geocontext.ru`, cookie `__Host-geo` и точным заголовком `Origin` для изменяющих методов.
4. Для создания, запуска и подписи передавайте `Idempotency-Key`; для изменения подписанного объекта — `If-Match` с актуальным `ETag`.
5. Сверяйте экраны и состояния с [руководством для фронтенда](frontend.md), а точные поля — с [HTTP API](api.md), [OpenAPI](service-foundations.openapi.json) и [JSON Schema](schemas/foundation-run.schema.json).

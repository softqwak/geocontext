# MVP-00. От документа до цитаты

Срез `74b584e`. В таблице приведены проверки кода и тестовые сценарии. На момент среза работа с реальными моделями на стенде не была подтверждена ни на одном шаге; проверка MVP-03 от 22.12.2026 описана в [RAG](rag/README.md).

| Шаг | Реализация | Покрытие и пределы |
| --- | --- | --- |
| Загрузка | [DocumentEndpoints](https://github.com/softqwak/geocontext/blob/74b584e/src/GeoContext.Web/DocumentEndpoints.cs) проверяет сессию. [KnowledgeService.Upload](https://github.com/softqwak/geocontext/blob/74b584e/src/GeoContext.Application/KnowledgeService.cs) создаёт версию в [Revisions](https://github.com/softqwak/geocontext/blob/74b584e/src/GeoContext.Infrastructure/ResearchStore.cs), сохраняет оригинал по SHA-256 и состояние индекса. | [KnowledgeServiceTests](https://github.com/softqwak/geocontext/blob/74b584e/tests/GeoContext.UnitTests/KnowledgeServiceTests.cs) проверяет повторную загрузку и изоляцию. Запись файла и базы раздельная. |
| Индексация | [HttpRagClient](https://github.com/softqwak/geocontext/blob/74b584e/src/GeoContext.Infrastructure/RagClient.cs) подписывает область владельца и версий. [RagService](https://github.com/softqwak/geocontext/blob/74b584e/rag/GeoContext.Rag/Service.cs) обрабатывает задание, проверяет оригинал, вызывает [разбор и разбиение](https://github.com/softqwak/geocontext/blob/74b584e/rag/GeoContext.Rag/Ingest.cs). GET версии обновляет состояние. | [ScopeAndIngestTests](https://github.com/softqwak/geocontext/blob/74b584e/tests/GeoContext.Rag.Tests/ScopeAndIngestTests.cs), [RagServiceTests](https://github.com/softqwak/geocontext/blob/74b584e/tests/GeoContext.Rag.Tests/RagServiceTests.cs). По умолчанию в тестах используются имитации эмбеддингов и индекса. |
| Поиск и генерация | Контекст задаёт список версий. Сервис выбирает фрагменты, ранжирует и нумерует их для [модели](https://github.com/softqwak/geocontext/blob/74b584e/rag/GeoContext.Rag/Providers.cs). | [InteropTests](https://github.com/softqwak/geocontext/blob/74b584e/tests/GeoContext.Rag.Tests/InteropTests.cs) использует HTTP до RAG, временную SQLite и fake. Модель копирует фрагмент, качество вывода не измеряется. |
| Сохранение | [API RAG](https://github.com/softqwak/geocontext/blob/74b584e/src/GeoContext.Web/RagEndpoints.cs) передаёт поток. RunAsync сверяет номера и область документов, [Notebook](https://github.com/softqwak/geocontext/blob/74b584e/src/GeoContext.Domain/Research.cs) готовит запуск с результатом или сбоем. | KnowledgeServiceTests проверяет чужую версию, отмену и отказ. В исходном срезе нет сверки chunkId с выданным источником, текста фрагмента и признака поставщика в результате. |

## Первый разрыв

InteropTests создаёт problem и context через прямой Append. Для нового владельца HTTP-маршрута их создания в этой модели нет. [API v2](https://github.com/softqwak/geocontext/blob/74b584e/src/GeoContext.Web/FoundationEndpoints.cs) использует [FoundationService.RunResearch](https://github.com/softqwak/geocontext/blob/74b584e/src/GeoContext.Application/FoundationService.cs), подписанные материалы и [детерминированный исполнитель](https://github.com/softqwak/geocontext/blob/74b584e/src/GeoContext.Application/FoundationServices.cs). Его адреса не разрешаются в Notebook. Запуск RAG не создаёт отчёт v2. Ближайшая задача MVP-03 — открыть путь от версии документа до сохраняемого ответа владельца, проверить источник и отказ поставщика. Переход на схему 5 удаляет прежние недокументные записи в [Store.Upgrade](https://github.com/softqwak/geocontext/blob/74b584e/src/GeoContext.Infrastructure/Store.cs). Для опыта нужна новая временная база.

## Ожидания до прогона

Вымышленные [правило A](../tests/fixtures/mvp/A.txt), [похожее правило B](../tests/fixtures/mvp/B.txt) и [полигоны](../tests/fixtures/mvp/zones.geojson) версии 1 в CRS84, долгота и широта. Вопрос для одного текста — «Что запрещено внутри зоны A?» Ожидается строительство, ссылка [1] на A с точным фрагментом и версией. Для будущей геопроверки порядок объектов — участок, затем A.

| Вход | Ожидаемый вывод |
| --- | --- |
| partial | Пересечение внутренних областей, запрет строительства только в общей части. Показать её на карте с версиями и ссылкой на A. |
| touch | Только общая граница. Правило A прямо исключает её. |
| outside | Нет пересечения с A. Нахождение в B не обосновывает запрет строительства по A. |
| partial, доступен только B | Сохранить факт пересечения с A. Для вывода о запрете данных недостаточно. |

Карта и DE-9IM относятся к MVP-06/07. Перед отдельным испытанием Ollama, Qdrant и реранкера измерить свободное место, объём весов и прирост индекса на малой выборке. Массовую переиндексацию здесь не выполнять.

## Карта путей на MVP-00

Сверка с [целевой структурой](repository-structure.md). Перемещений для запуска не требуется.

| Область | Фактическое место и зависимости при переносе |
| --- | --- |
| API и данные | Четыре проекта в `src/` совпадают с планом. Хранение сосредоточено в Store, ResearchStore, FoundationStore и RagClient в корне Infrastructure. Подпись входа проверяет Application. Выделенных Storage, CyberCore и Spatial нет. Пути проектов используют GeoContext.slnx, корневой Dockerfile, тесты и deploy/docker/Docs.Dockerfile. |
| Приём, разбор, фрагменты | В `rag/GeoContext.Rag/` задания ведут Jobs.cs и Service.cs, разбор и Chunker находятся в Ingest.cs. Dockerfile сервиса копирует проект целиком. Изменение его корня затронет также корневой Dockerfile и ссылки тестов. |
| Индекс, поиск, генерация | VectorIndex.cs и Providers.cs содержат адаптеры индекса, эмбеддингов, ранжирования и генерации. Service.cs объединяет поиск, подготовку контекста и Citations. Внутренний контракт находится в `rag/openapi.yaml`, v2 в `docs/service-foundations.openapi.json`. Их перенос затронет DocFX и список разрешённых файлов .dockerignore. |
| Проверки | Все три проекта тестов уже в `tests/`. Набор MVP добавлен в `tests/fixtures/mvp/`. CI в `.github/workflows/ci.yml` запускает решение, Python и сборку docs/rag. Выпуска по манифесту пока нет в этом процессе. |
| Кабинет и поставка | Локальный compose.yaml использует соседние исходники кабинета, gateway/Caddyfile и привязки deploy/rag. Перенос меняет пути Compose и проверки изоляции. Клиент и его требования относятся к geocontext-fronted, образы по digest и установочные профили — к geocontext-distribution. Их содержимое отдельно не проверялось. |

## Воспроизведение MVP-03 после аудита

Из корня с .NET 10 выполните

```powershell
dotnet test tests/GeoContext.Rag.Tests -c Release --filter FullyQualifiedName~DocumentReportSurvivesModelFailure
```

[Сценарий](https://github.com/softqwak/geocontext/blob/main/tests/GeoContext.Rag.Tests/DocumentRunTests.cs) прошёл на двух локальных HTTP-серверах с временной SQLite и синтетическими сессиями. Загружен A.txt, проверены ожидание индексации, ответ о строительстве, точный текст фрагмента, версия и номер ссылки. Второй владелец получил 404. При отказе генерации доступны список, оригинал и прежний отчёт. Fake и адаптер Ollama различимы в сохранённых параметрах. Ответ HTTP для Ollama имитирован. Живые модели, Qdrant, GPU, вход через агента, кабинет и вычисление геометрии в этот прогон не входят. [Процедура через API](rag/README.md).

## Проверка RAG на локальном стенде

22.12.2026 MVP-03 проверен на локальном стенде с реальными моделями: Ollama 0.34.4 (`bge-m3`, `qwen3:4b`), реранкер `bge-reranker-v2-m3` и Qdrant. Через вход владельца загружен `tests/fixtures/mvp/A.txt`, версия проиндексирована. Запуск `fast` по вопросу «Что запрещено внутри зоны A?» завершился за 13 с: `parameters.provider = ollama`, `model = qwen3:4b`, ответ содержит `[1]`, а цитата — точный `quote` из A.txt с верным `docId` и `docVersion`. Сохранённый отчёт читается по адресу запуска. При остановленной Ollama запуск вернул HTTP 200 с `failure = "Ollama вернула ошибку"`, без ответа и результата; сбойный и прежний отчёты, список документов и оригинал остались доступны. На одном документе `geocontext_database` вырос с 840 КБ до 1,12 МБ, `rag-data` — с 20 КБ до 21,4 КБ; массовая переиндексация не выполнялась. В ответе `qwen3:4b` перед итоговой фразой встречаются служебные рассуждения и закрывающий тег, хотя итог и цитата корректны.

Локальный шлюз направляет `POST /api/rag/document-runs` отдельным маршрутом с лимитом тела 64 КБ и таймаутами 180 с: генерация выполняется до ответа, а вопрос до 8192 символов не помещается в общий лимит 16 КБ. Публичный `geocontext.ru` остаётся витриной без API и RAG.

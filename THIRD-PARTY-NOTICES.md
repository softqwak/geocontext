# Реестр сторонних компонентов

Собственный код Геоконтекста — MIT, Valentin Kuzichev Cybercore. Зависимости сохраняют собственные лицензии.

## NuGet

[Снимок прямых и транзитивных зависимостей](docs/packages.md) генерирует scripts/licenses.py из восстановленных project.assets.json и nuspec. Проверка отклоняет новые прямые зависимости без выражения MIT. Исключения по имени и лицензии ограничены следующими пакетами.

- PdfPig 0.1.16 — Apache-2.0, извлечение текста PDF.
- xunit и xunit.runner.visualstudio — Apache-2.0, только для тестов.
- SQLitePCLRaw.lib.e_sqlite3 — Public Domain согласно LICENSE.txt пакета.

UNKNOWN означает отсутствие современного поля license. У транзитивного xunit.abstractions 2.0.3 имеется [ссылка поставщика на условия](https://raw.githubusercontent.com/xunit/xunit/master/license.txt). Перед перераспространением бинарных сборок проверьте включённые уведомления и полные тексты лицензий.

## Инфраструктура и инструменты

| Компонент | Назначение | Условия |
|---|---|---|
| .NET SDK и ASP.NET Runtime, образы mcr.microsoft.com/dotnet/sdk и aspnet 10.0 | Сборка и выполнение | .NET под MIT, отдельные лицензии базового дистрибутива и включённых компонентов |
| DocFX 2.78.3 | Генерация документации | MIT, зависимости инструмента сохраняют свои лицензии |
| caddy:2-alpine | Шлюз и статический сайт | Caddy под Apache-2.0, пакеты Alpine имеют собственные лицензии |
| Cybercore Agent 06fa010 | Независимый тестовый узел | В локальном корне репозитория не найден LICENSE. Собирается отдельно из предоставленных исходников. Права на распространение не предполагаются |
| Docker Compose, Docker Desktop | Оркестрация | Compose под Apache-2.0, для Desktop действуют условия поставщика |
| Certbot 5.4.0 | Выпуск сертификата IP | Apache-2.0, отдельные лицензии компонентов образа |
| age и age-keygen | Шифрование копий, устанавливаются владельцем | BSD-3-Clause |
| OpenSSL 3 | Временный сертификат для проверок | Apache-2.0 |
| Tailscale Funnel | Необязательная публикация через внешний сервис | Условия поставщика |
| PowerShell, Python | Сценарии запуска и проверок | MIT для PowerShell Core, PSF License для CPython |
| GitHub Actions | Внешний CI | Условия GitHub, actions/checkout и actions/setup-dotnet под MIT |
| llama.cpp server, образ ghcr.io/ggml-org/llama.cpp:server | Сервер моделей в образах embedding и reranker | MIT, зависимости образа сохраняют свои лицензии |
| bge-m3 (BAAI/bge-m3), GGUF Q8_0 | Локальные эмбеддинги в образе embedding | MIT, условия модели BAAI/bge-m3 |
| bge-reranker-v2-m3 (BAAI/bge-reranker-v2-m3), GGUF Q8_0 | Локальный реранкер в образе reranker | Apache-2.0, условия модели BAAI/bge-reranker-v2-m3 |

Инструмент слоёв использует MaxRev.Gdal.Core и MaxRev.Gdal.*Runtime.Minimal 3.13.4.708 (MIT), GDAL и его нативные зависимости, а также NetTopologySuite 2.6.0 (BSD-3-Clause). Лицензии сторонних компонентов поставки действуют отдельно. Тексты лицензий инструмента находятся в `tools/GeoContext.Layers/licenses`.

Автоматическая проверка прямых NuGet-пакетов не охватывает содержимое ОС и образы сторонних поставщиков.

Отдельный GeoContext-Frontend ведёт собственный реестр npm-зависимостей. Прямые библиотеки SPA под MIT. TypeScript под Apache-2.0 используется для сборки и проверки типов. Реестр и команда проверки описаны в локальном репозитории кабинета.

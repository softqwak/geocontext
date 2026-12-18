# Геоконтекст 0.2.1 (geocontext)

После входа через Кагент можно [провести ручное исследование](docs/research.md), сохранить результат по постоянному адресу и обосновать утверждение. Поиск работает по сохранённым объектам владельца. Автоматический анализ документов и вычисление пространственных отношений остаются в планах.

На запущенном локальном стенде начните с [учебных примеров](https://geocontext.localhost/workspace/example). В примере с маяком видно, как три проверки дают ответ на один общий вопрос. Затем откройте [новое исследование](https://geocontext.localhost/workspace/new) или [поиск](https://geocontext.localhost/workspace/search).

**Перед обновлением** сохраните копию томов. Приложение добавит в geo.db таблицу версий и сохранит прежние записи. [Схему SQLite 3](docs/adr/0006-local-research.md) старый исполняемый файл открыть не сможет.

[Концепция](CONCEPT.md) · [Архитектура](ARCHITECTURE.md) · [Участие](CONTRIBUTING.md) · [Безопасность](SECURITY.md) · [Изменения](CHANGELOG.md)

Собственный код распространяется по MIT. Copyright (c) 2026 Valentin Kuzichev Cybercore. [Сторонние компоненты](THIRD-PARTY-NOTICES.md) сохраняют свои условия.

Для размещения информационной страницы без домена см. [публикацию по IP](docs/production.md). Локальный вход по-прежнему предназначен только для тестирования.

## Запуск

### Весь локальный стенд после перезагрузки

Для уже настроенного стенда запустите Docker Desktop, дождитесь готовности Linux-контейнеров и выберите одну команду в PowerShell из каталога GeoContext.

```powershell
# Шлюз, два тестовых агента и Геоконтекст со сборкой текущего кода
.\scripts\start-local.ps1

# Дополнительно собрать и запустить сайт документации
.\scripts\start-local.ps1 -WithDocs

# Быстрый запуск всех компонентов из ранее собранных образов
.\scripts\start-local.ps1 -WithDocs -NoBuild
```

Скрипт ждёт готовности шлюза и агентов перед запуском приложения. Образы агентов должны быть собраны при первой установке. Ключ `-NoBuild` можно использовать и без `-WithDocs`. Изменения исходников попадут в контейнеры после следующей сборки. Пароли, тома агентов и доверие HTTPS повторно настраивать не требуется.

### Только приложение и документация

В PowerShell из каталога GeoContext выполните

```powershell
.\scripts\start.ps1
.\scripts\build-api-docs.ps1
```

Эти команды управляют только приложением и сайтом. Для локальных адресов нужен запущенный [отдельный шлюз](docs/adr/0002-gateway.md). Если стенд уже перенесён с версии 0.2, повторная инициализация не требуется.

- [Геоконтекст](https://geocontext.localhost) · [Документация](https://docs.geocontext.localhost)
- [Первый агент](https://agent1.localhost) · [Второй агент](https://agent2.localhost)

При входе выберите агента или задайте другой HTTPS-адрес. Введите пароль только на сайте соответствующего агента. Для тестовой установки пароли хранятся вне приложения в `../cybercore-agents/.local/agent1.txt` и `agent2.txt`. Сессия приложения действует 30 минут. Выход завершает только эту сессию. На общем компьютере выйдите также из самого агента.

## Первая установка на чистой машине

Нужны Docker Desktop с Linux-контейнерами и Compose, PowerShell и свободные локальные порты 80 и 443. Для первого скачивания образов и сборки потребуется сеть. Для двух тестовых агентов разместите исходники cybercore-agent (проверена ревизия 06fa010) рядом с GeoContext. При подключении существующего внешнего агента пропустите установку cybercore-agents.

Скопируйте шаблоны один раз в **отсутствующие** соседние каталоги. Последующие обновления каждого узла выполняйте отдельно в его собственной папке.

```powershell
Copy-Item deploy/standalone/cybercore-gateway .. -Recurse
Copy-Item deploy/standalone/cybercore-agents .. -Recurse
& { Push-Location ../cybercore-gateway; try { ./start.ps1 -Initialize } finally { Pop-Location } }
& { Push-Location ../cybercore-agents; try { ./start.ps1 -Initialize } finally { Pop-Location } }
```

Ключ -Initialize предназначен только для пустого стенда. Для существующих томов выполняйте start.ps1 без параметров в соответствующей папке. Обычный запуск GeoContext не требует исходников агента.

## Доверие HTTPS

Устанавливайте только корневой сертификат своего шлюза. Доверие распространяется на все сайты текущего пользователя. Берегите том с ключом центра сертификации. После переноса существующего тома прежнее доверие сохраняется.

```powershell
certutil -dump ../cybercore-gateway/.local/root.crt
Import-Certificate -FilePath (Resolve-Path ../cybercore-gateway/.local/root.crt).Path -CertStoreLocation Cert:\CurrentUser\Root
```

Запишите отпечаток и перезапустите браузер. Для отмены удалите только этот отпечаток через certmgr.msc. Для проверки скриптами установка доверия не требуется.

## Управление из каталога GeoContext

```powershell
docker compose --profile docs ps
.\scripts\diagnose.ps1
docker compose --profile test run --rm --build tests
python scripts/smoke.py --secrets ../cybercore-agents/.local
.\scripts\stop.ps1
python scripts/smoke.py --agents-only --secrets ../cybercore-agents/.local
```

Интеграционная проверка требует Python 3 и явного доступа к секретам тестового стенда. Сервер не монтирует эти файлы. Остановка приложения сохраняет тома. Подробности см. в [диагностике](docs/operations.md).

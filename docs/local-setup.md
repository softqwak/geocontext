# Локальный стенд разработчика

Понадобятся PowerShell, Docker с Linux-контейнерами и Compose v2. Клонируйте репозитории сервера и кабинета в соседние каталоги. Для другой структуры задайте путь к кабинету через `GEO_FRONTEND_CONTEXT`. Освободите локальный порт 9443 (шлюз тестового стенда слушает только `127.0.0.1:9443`).

```powershell
git clone https://github.com/softqwak/geocontext.git
git clone https://github.com/softqwak/geocontext-fronted.git
cd geocontext
.\scripts\start-local.ps1
```

Откройте [локальный кабинет](https://geocontext.localhost:9443). Шлюз обслуживает кабинет и API на одном адресе. Для входа нужен работающий агент Cybercore с HTTPS-адресом. Пароль вводится у агента. Скрипт экспортирует сертификат локального шлюза в `.local/root.crt`. Если Windows не доверяет этому шлюзу, проверьте сертификат перед импортом в хранилище текущего пользователя.

```powershell
certutil -dump .local/root.crt
Import-Certificate -FilePath (Resolve-Path .local/root.crt).Path -CertStoreLocation Cert:\CurrentUser\Root
```

Ключ `-WithDocs` добавляет [сайт документации](https://docs.geocontext.localhost:9443), `-WithRag` — поиск по документам. Для RAG предварительно [настройте модели](../deploy/rag/README.md). При повторном запуске с готовыми образами можно указать `-NoBuild`. Для встроенного интерфейса без Docker см. [сборку и запуск на Windows](portable.md).

Перед обновлением сохраните согласованную копию томов. После перехода базы на схему 7 предыдущая версия приложения не сможет её открыть. Условия альфа-установки и проверки выпуска описаны в [руководстве по поставке](alpha.md).

## Проверка и остановка

Выполните `docker compose --profile docs --profile rag ps` и откройте `https://geocontext.localhost:9443/health`. Для остановки всех профилей с сохранением томов выполните `docker compose --profile docs --profile rag down`. Если возникла ошибка, откройте [диагностику](operations.md).

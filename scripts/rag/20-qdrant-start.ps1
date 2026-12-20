# 20-qdrant-start.ps1 — запустить Qdrant в Docker (docker compose up -d) и дождаться готовности.
# Требует запущенный Docker Desktop (после перезагрузки ПК и входа в Windows он стартует сам).
. "$PSScriptRoot\_common.ps1"
$ErrorActionPreference = 'Continue'   # нативные команды (ollama/docker/curl) пишут прогресс в stderr — не считаем это ошибкой

Write-Title 'Qdrant: запуск'
$docker = Get-DockerCmd
if (-not $docker) { Write-Err 'Docker не найден. Установите/запустите Docker Desktop.'; exit 1 }
if (-not (Test-DockerRunning)) { Write-Err 'Движок Docker недоступен. Запустите Docker Desktop, дождитесь статуса Running и повторите.'; exit 1 }
if (-not (Test-Path $QdrantCompose)) { Write-Err "не найден $QdrantCompose"; exit 1 }
if (-not (Test-Path $QdrantConfig)) { Write-Err "не найден $QdrantConfig"; exit 1 }

$env:QDRANT_SNAPSHOTS = $QdrantSnapshots
$env:QDRANT_CONFIG = $QdrantConfig

& $docker compose -f $QdrantCompose up -d
if ($LASTEXITCODE -ne 0) { Write-Err "docker compose up завершился с кодом $LASTEXITCODE"; exit 1 }

if (Wait-Http "$QdrantUrl/readyz" 120) {
    $ver = ''
    try { $ver = (Get-Json "$QdrantUrl/").version } catch {}
    Write-Ok "Qdrant готов: $QdrantUrl (версия $ver)"
    Write-Info "Веб-дашборд: $QdrantUrl/dashboard   gRPC: 127.0.0.1:6334"
} else {
    Write-Warn 'Qdrant не ответил за 120 с (первый запуск может скачивать образ). Проверьте: 23-qdrant-logs.ps1'
    exit 1
}

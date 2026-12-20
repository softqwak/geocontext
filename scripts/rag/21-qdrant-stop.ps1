# 21-qdrant-stop.ps1 — остановить Qdrant. Данные в томе rag_qdrant_storage сохраняются.
# Параметры: -Down — не только остановить, но и удалить контейнер (том с данными всё равно сохраняется).
param([switch]$Down)
. "$PSScriptRoot\_common.ps1"
$ErrorActionPreference = 'Continue'   # нативные команды (ollama/docker/curl) пишут прогресс в stderr — не считаем это ошибкой

Write-Title 'Qdrant: остановка'
$docker = Get-DockerCmd
if (-not $docker -or -not (Test-DockerRunning)) { Write-Info 'Docker не запущен — Qdrant и так не работает'; exit 0 }
$env:QDRANT_SNAPSHOTS = $QdrantSnapshots
$env:QDRANT_CONFIG = $QdrantConfig

if ($Down) { & $docker compose -f $QdrantCompose down } else { & $docker compose -f $QdrantCompose stop }
if ($LASTEXITCODE -eq 0) { Write-Ok 'Qdrant остановлен (данные сохранены)' } else { Write-Err "docker compose завершился с кодом $LASTEXITCODE" }

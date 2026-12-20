# 23-qdrant-logs.ps1 — логи Qdrant из Docker.
# По умолчанию показывает последние строки. -Follow — следить в реальном времени (Ctrl+C для выхода).
# -Save — сохранить последние строки в файл C:\Users\valya\rag\qdrant\logs\qdrant-ГГГГММДД-ЧЧММСС.log.
# Параметры: -Tail 100, -SaveLines 5000.
param([int]$Tail = 100, [switch]$Follow, [switch]$Save, [int]$SaveLines = 5000)
. "$PSScriptRoot\_common.ps1"
$ErrorActionPreference = 'Continue'   # нативные команды (ollama/docker/curl) пишут прогресс в stderr — не считаем это ошибкой

$docker = Get-DockerCmd
if (-not $docker) { Write-Err 'Docker не найден'; exit 1 }
if (-not (Test-DockerRunning)) { Write-Err 'Docker Desktop не запущен'; exit 1 }

if ($Save) {
    $file = Join-Path $QdrantLogs ("qdrant-{0}.log" -f (Get-Date -Format 'yyyyMMdd-HHmmss'))
    & $docker logs qdrant --tail $SaveLines 2>&1 | Out-File -FilePath $file -Encoding UTF8
    if (Test-Path $file) {
        $lines = (Get-Content $file | Measure-Object -Line).Lines
        Write-Ok "сохранено $lines строк -> $file"
    } else { Write-Warn 'контейнер qdrant не найден или логов нет' }
    exit 0
}

if ($Follow) { & $docker logs -f --tail $Tail qdrant }
else { & $docker logs --tail $Tail qdrant 2>&1 | ForEach-Object { Write-Host $_ } }

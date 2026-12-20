# 25-qdrant-restore.ps1 — восстановить коллекцию Qdrant из снапшота (.snapshot из бэкапа).
# ВНИМАНИЕ: содержимое коллекции с тем же именем будет заменено данными из снапшота.
# Останавливать Qdrant не нужно. Для защиты от случайного запуска нужен -Force.
# Пример: .\25-qdrant-restore.ps1 -Collection rag_chunks -SnapshotPath "C:\Users\valya\rag\qdrant\backups\20261220-180000\rag_chunks\rag_chunks-....snap" -Force
param([Parameter(Mandatory = $true)][string]$Collection, [Parameter(Mandatory = $true)][string]$SnapshotPath, [switch]$Force)
. "$PSScriptRoot\_common.ps1"
$ErrorActionPreference = 'Continue'   # нативные команды (ollama/docker/curl) пишут прогресс в stderr — не считаем это ошибкой

Write-Title "Qdrant: восстановление коллекции '$Collection'"
if (-not (Test-Http "$QdrantUrl/readyz")) { Write-Err 'Qdrant не отвечает — запустите 20-qdrant-start.ps1'; exit 1 }
if (-not (Test-Path $SnapshotPath)) { Write-Err "файл снапшота не найден: $SnapshotPath"; exit 1 }
$full = (Resolve-Path $SnapshotPath).Path

$exists = $false
try { $null = Get-Json "$QdrantUrl/collections/$Collection"; $exists = $true } catch {}
if ($exists -and -not $Force) {
    Write-Warn "коллекция '$Collection' уже существует и будет заменена. Повторите с параметром -Force, если это то, что нужно."
    exit 1
}

$curl = (Get-Command curl.exe -ErrorAction SilentlyContinue).Source
if (-not $curl) { Write-Err 'не найден curl.exe'; exit 1 }

Write-Info "загружаю $([IO.Path]::GetFileName($full)) ..."
$resp = & $curl -sS --max-time 600 -X POST "$QdrantUrl/collections/$Collection/snapshots/upload?priority=snapshot" -F "snapshot=@$full" 2>&1
if ($LASTEXITCODE -ne 0) { Write-Err "curl завершился с кодом $LASTEXITCODE : $resp"; exit 1 }
Write-Info ($resp -join ' ')

# ждём, пока коллекция станет green
$deadline = (Get-Date).AddSeconds(120)
do {
    Start-Sleep -Milliseconds 800
    try { $info = (Get-Json "$QdrantUrl/collections/$Collection").result } catch { $info = $null }
} while ($info -and $info.status -ne 'green' -and (Get-Date) -lt $deadline)

if ($info) { Write-Ok "коллекция '$Collection' восстановлена: точек $($info.points_count), статус $($info.status)" }
else { Write-Warn 'не удалось проверить статус коллекции — проверьте 22-qdrant-status.ps1' }

# 11-reranker-stop.ps1 — остановить реранкер, освободить VRAM.
# Параметры: -Port 8081.
param([int]$Port = 8081)
. "$PSScriptRoot\_common.ps1"

Write-Title 'Остановка реранкера'
$stopped = $false
if (Test-Path $RerankerPid) {
    $procId = (Get-Content $RerankerPid -ErrorAction SilentlyContinue | Select-Object -First 1)
    if ($procId -match '^\d+$') {
        $pr = Get-Process -Id ([int]$procId) -ErrorAction SilentlyContinue
        if ($pr) { Stop-Process -Id $pr.Id -Force; Write-Ok "остановлен процесс llama-server (PID $procId)"; $stopped = $true }
    }
    Remove-Item $RerankerPid -Force -ErrorAction SilentlyContinue
}
# на случай, если PID-файл потерян — ищем по порту
Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue | ForEach-Object {
    $owner = Get-Process -Id $_.OwningProcess -ErrorAction SilentlyContinue
    if ($owner -and $owner.ProcessName -match 'llama-server') { Stop-Process -Id $owner.Id -Force; Write-Ok "остановлен llama-server на порту $Port (PID $($owner.Id))"; $stopped = $true }
}
if (-not $stopped) { Write-Info 'реранкер не был запущен' }

# 05-gpu-monitor.ps1 — живой мониторинг GPU: память, загрузка, температура, потребление.
# Параметры: -Interval 1 (секунды между замерами), -Count 0 (0 = бесконечно, остановка Ctrl+C).
param([double]$Interval = 1, [int]$Count = 0)
$ErrorActionPreference = 'Stop'

$smi = Get-Command nvidia-smi -ErrorAction SilentlyContinue
if (-not $smi) { Write-Host 'nvidia-smi не найден' -ForegroundColor Red; exit 1 }

Write-Host ("{0}  {1}" -f 'Время', 'GPU: mem.used / mem.free | util | temp | power') -ForegroundColor Cyan
$i = 0
while ($true) {
    $out = & $smi.Source --query-gpu=memory.used,memory.free,utilization.gpu,temperature.gpu,power.draw --format=csv,noheader,nounits
    Write-Host ("{0:HH:mm:ss}  {1}" -f (Get-Date), $out)
    $i++
    if ($Count -gt 0 -and $i -ge $Count) { break }
    Start-Sleep -Milliseconds ([int]($Interval * 1000))
}

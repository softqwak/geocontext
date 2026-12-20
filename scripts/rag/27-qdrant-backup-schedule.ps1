# 27-qdrant-backup-schedule.ps1 — включить/выключить ежедневный автобэкап Qdrant через Планировщик задач Windows.
# Создаёт задачу "RAG-Qdrant-Backup": каждый день в -Time (по умолчанию 03:30) запускает 24-qdrant-backup.ps1.
# Задача работает под текущим пользователем (Docker Desktop работает только в его сессии); если Docker/Qdrant
# в этот момент не запущены — скрипт просто завершится с сообщением, ничего не сломав.
# Параметры: -Remove (удалить задачу), -Time "03:30", -Keep 7 (сколько наборов бэкапов хранить).
param([switch]$Remove, [string]$Time = '03:30', [int]$Keep = 7)
. "$PSScriptRoot\_common.ps1"

$TaskName = 'RAG-Qdrant-Backup'

if ($Remove) {
    Write-Title "Удаление задачи '$TaskName'"
    try { Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction Stop; Write-Ok 'задача удалена' }
    catch { Write-Info "задачи '$TaskName' нет" }
    exit 0
}

Write-Title "Регистрация ежедневного бэкапа Qdrant (задача '$TaskName')"
$backupScript = Join-Path $PSScriptRoot '24-qdrant-backup.ps1'
$arg = '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "{0}" -Keep {1}' -f $backupScript, $Keep
$action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument $arg
$trigger = New-ScheduledTaskTrigger -Daily -At $Time
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -MultipleInstances IgnoreNew -ExecutionTimeLimit (New-TimeSpan -Hours 1)
Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Settings $settings -Description 'Ежедневный бэкап локальной Qdrant (RAG): снапшоты коллекций + manifest.json, хранение последних -Keep наборов' -Force | Out-Null
$t = Get-ScheduledTask -TaskName $TaskName
$ti = Get-ScheduledTaskInfo -TaskName $TaskName
Write-Ok "задача создана: State=$($t.State), следующий запуск: $($ti.NextRunTime)"
Write-Info "бэкапы: $QdrantBackups (хранится наборов: $Keep)"
Write-Info 'Отключить автобэкап: .\27-qdrant-backup-schedule.ps1 -Remove'

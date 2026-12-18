# Запускать после успешной проверки up, backup и maintain под владельцем Docker Desktop.
$ErrorActionPreference = 'Stop'
$python = (Get-Command python -CommandType Application | Select-Object -First 1).Source
$script = Join-Path $PSScriptRoot 'manage.py'
& $python $script config
if ($LASTEXITCODE) { throw 'Проверьте конфигурацию узла.' }
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -MultipleInstances IgnoreNew
foreach ($action in 'maintain', 'backup') {
    $name = "GeoContext-production-$action"
    $hours = if ($action -eq 'maintain') { '00:00', '12:00' } else { '03:00' }
    $triggers = foreach ($hour in $hours) { New-ScheduledTaskTrigger -Daily -At $hour }
    $job = New-ScheduledTaskAction -Execute $python -Argument ('"{0}" {1}' -f $script, $action) -WorkingDirectory $PSScriptRoot
    Register-ScheduledTask -TaskName $name -Action $job -Trigger $triggers -Settings $settings
}

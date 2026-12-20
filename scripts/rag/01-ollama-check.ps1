# 01-ollama-check.ps1 — проверка состояния Ollama: API, адрес прослушивания, переменные, модели, GPU.
# Ничего не меняет. Запускать первым, если что-то с Ollama работает не так.
. "$PSScriptRoot\_common.ps1"

Write-Title 'Ollama: API и версия'
try {
    $v = Get-Json "$OllamaUrl/api/version"
    Write-Ok "API отвечает на $OllamaUrl (версия $($v.version))"
} catch {
    Write-Err "API не отвечает на $OllamaUrl. Запустите Ollama или скрипт 02-ollama-restart.ps1"
    exit 1
}

Write-Title 'Адрес прослушивания (должен быть только 127.0.0.1:11434)'
$listeners = Get-NetTCPConnection -LocalPort 11434 -State Listen -ErrorAction SilentlyContinue
if ($listeners) {
    foreach ($l in $listeners) {
        $line = "$($l.LocalAddress):$($l.LocalPort)"
        if ($l.LocalAddress -eq '127.0.0.1') { Write-Ok "loopback: $line" } else { Write-Warn "доступен извне: $line (должно быть только 127.0.0.1)" }
    }
} else { Write-Warn 'слушателей на порту 11434 не найдено' }

Write-Title 'Пользовательские переменные OLLAMA_*'
[Environment]::GetEnvironmentVariables('User').GetEnumerator() | Where-Object Key -match 'OLLAMA' | Sort-Object Key | ForEach-Object { Write-Info "$($_.Key)=$($_.Value)" }
$machineHost = [Environment]::GetEnvironmentVariable('OLLAMA_HOST', 'Machine')
Write-Info "Machine OLLAMA_HOST=$machineHost"

Write-Title 'Загруженные модели (ollama ps)'
if (Test-Path $OllamaExe) { & $OllamaExe ps } else { Write-Warn "не найден $OllamaExe" }

Write-Title 'Установленные модели (ollama list)'
if (Test-Path $OllamaExe) { & $OllamaExe list }

Write-Title 'GPU сейчас'
$smi = Get-Command nvidia-smi -ErrorAction SilentlyContinue
if ($smi) { & $smi.Source --query-gpu=name,memory.total,memory.used,memory.free,utilization.gpu,temperature.gpu,power.draw --format=csv } else { Write-Warn 'nvidia-smi не найден' }

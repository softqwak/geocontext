# 02-ollama-restart.ps1 — корректный перезапуск Ollama.
# Важно: завершает и дочерние llama-server.exe. Если убить только "ollama app"/"ollama",
# осиротевшие llama-server остаются в памяти и держат VRAM (7B начинает уходить на CPU).
# Параметры: -NoStart — только остановить, не запускать.
param([switch]$NoStart)
. "$PSScriptRoot\_common.ps1"

Write-Title 'Остановка Ollama (app, server, llama-server)'
Get-Process -Name 'ollama app','ollama','llama-server' -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Info "останавливаю $($_.ProcessName) (PID $($_.Id))"
    Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue
}
Start-Sleep -Seconds 2
$left = @(Get-Process -Name 'ollama app','ollama','llama-server' -ErrorAction SilentlyContinue)
if ($left.Count -gt 0) { Write-Warn "остались процессы: $($left.ProcessName -join ', ')" } else { Write-Ok 'все процессы Ollama остановлены' }

if ($NoStart) { Write-Info 'Запуск пропущен (-NoStart)'; exit 0 }

Write-Title 'Запуск Ollama'
if (-not (Test-Path $OllamaApp)) { Write-Err "не найден $OllamaApp"; exit 1 }
Import-OllamaUserEnv   # чтобы приложение получило актуальные OLLAMA_* из реестра, даже если окно PowerShell открыто давно
Start-Process -FilePath $OllamaApp
if (Wait-Http "$OllamaUrl/api/version" 40) { Write-Ok 'API поднялся' } else { Write-Err 'API не поднялся за 40 секунд — смотрите %LOCALAPPDATA%\Ollama\server.log'; exit 1 }

Write-Title 'Проверка'
$listeners = Get-NetTCPConnection -LocalPort 11434 -State Listen -ErrorAction SilentlyContinue
foreach ($l in $listeners) { Write-Info "слушает: $($l.LocalAddress):$($l.LocalPort)" }
$log = Join-Path $env:LOCALAPPDATA 'Ollama\server.log'
if (Test-Path $log) {
    $cfg = Get-Content $log -Encoding UTF8 | Select-String 'server config' | Select-Object -Last 1
    if ($cfg) {
        $m = [regex]::Match($cfg.Line, 'OLLAMA_CONTEXT_LENGTH:\S+|OLLAMA_FLASH_ATTENTION:\S+|OLLAMA_HOST:\S+|OLLAMA_KV_CACHE_TYPE:\S+|OLLAMA_MAX_LOADED_MODELS:\S+|OLLAMA_NUM_PARALLEL:\S+')
        $vals = [regex]::Matches($cfg.Line, 'OLLAMA_(CONTEXT_LENGTH|FLASH_ATTENTION|HOST|KV_CACHE_TYPE|MAX_LOADED_MODELS|NUM_PARALLEL):\S+') | ForEach-Object { $_.Value }
        Write-Info ("конфиг: " + ($vals -join ' | '))
    }
}

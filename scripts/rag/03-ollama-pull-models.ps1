# 03-ollama-pull-models.ps1 — скачать/обновить модели Ollama для RAG и зарегистрировать T-lite из GGUF.
# Обязательные: bge-m3 (эмбеддинги), qwen2.5:7b-instruct (основная LLM), qwen3:4b (быстрая LLM).
# -IncludeOptional — дополнительно gemma3:4b (~3.3 ГБ).
# T-lite-it-2.1 регистрируется из уже скачанного GGUF (C:\Users\valya\rag\models\t-lite-it-2.1), если файл на месте.
param([switch]$IncludeOptional)
. "$PSScriptRoot\_common.ps1"
$ErrorActionPreference = 'Continue'   # нативные команды (ollama/docker/curl) пишут прогресс в stderr — не считаем это ошибкой

if (-not (Test-Path $OllamaExe)) { Write-Err "не найден $OllamaExe"; exit 1 }
if (-not (Test-Http "$OllamaUrl/api/version")) { Write-Err 'Ollama не запущена — сначала 02-ollama-restart.ps1'; exit 1 }

$models = @('bge-m3', 'qwen2.5:7b-instruct', 'qwen3:4b')
if ($IncludeOptional) { $models += 'gemma3:4b' }

foreach ($m in $models) {
    Write-Title "ollama pull $m"
    # прогресс-бары Ollama заменяем на одну строку в конце
    & $OllamaExe pull $m *> $null
    if ($LASTEXITCODE -eq 0) { Write-Ok "$m готова" } else { Write-Err "не удалось скачать $m (код $LASTEXITCODE)" }
}

# --- T-lite-it-2.1 из локального GGUF ---
$tliteDir = Join-Path $ModelsDir 't-lite-it-2.1'
$tliteGguf = Join-Path $tliteDir 'T-lite-it-2.1-Q4_K_M.gguf'
$tliteModelfile = Join-Path $tliteDir 'Modelfile'
if (Test-Path $tliteGguf) {
    $installed = (& $OllamaExe list) -join "`n"
    if ($installed -match 't-lite-it-2\.1') {
        Write-Ok 't-lite-it-2.1 уже зарегистрирована в Ollama'
    } elseif (Test-Path $tliteModelfile) {
        Write-Title 'ollama create t-lite-it-2.1 (из GGUF, ~5 ГБ, займёт минуту)'
        & $OllamaExe create t-lite-it-2.1 -f $tliteModelfile *> $null
        if ($LASTEXITCODE -eq 0) { Write-Ok 't-lite-it-2.1 зарегистрирована' } else { Write-Err "ollama create завершился с кодом $LASTEXITCODE" }
    } else {
        Write-Warn "GGUF есть, но нет Modelfile: $tliteModelfile"
    }
} else {
    Write-Info 'GGUF T-lite-it-2.1 не найден — шаг регистрации T-lite пропущен'
}

Write-Title 'Итог: ollama list'
& $OllamaExe list
Write-Info ("Свободно на C: {0:N2} ГБ" -f ((Get-PSDrive C).Free / 1GB))

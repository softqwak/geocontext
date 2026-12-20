# 04-ollama-benchmark.ps1 — замер скорости генерации и эмбеддингов на текущих настройках.
# Загружает модели на GPU на несколько десятков секунд; после — выгрузит их (keep_alive 0).
# Параметры: -Tokens 128 (длина ответа), -SkipEmbed (не мерить эмбеддинги).
param([int]$Tokens = 128, [switch]$SkipEmbed)
. "$PSScriptRoot\_common.ps1"

if (-not (Test-Http "$OllamaUrl/api/version")) { Write-Err 'Ollama не запущена — 02-ollama-restart.ps1'; exit 1 }

$installed = ((Get-Json "$OllamaUrl/api/tags").models | ForEach-Object { $_.name }) -join ' '
$prompt = 'Перечисли три преимущества локальной RAG-системы. Кратко, по-русски.'

$tests = @(
    @{ model = 'qwen2.5:7b-instruct'; think = $null },
    @{ model = 'qwen3:4b';            think = $false },
    @{ model = 't-lite-it-2.1';       think = $null }
)

Write-Title "Генерация (по $Tokens токенов, контекст по умолчанию)"
foreach ($t in $tests) {
    $base = ($t.model -split ':')[0]
    if ($installed -notmatch [regex]::Escape($base)) { Write-Info "$($t.model): не установлена — пропуск"; continue }
    $body = @{ model = $t.model; prompt = $prompt; stream = $false; keep_alive = '2m'; options = @{ num_predict = $Tokens; temperature = 0.2 } }
    if ($null -ne $t.think) { $body.think = $t.think }
    try {
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $r = Post-Json "$OllamaUrl/api/generate" $body 600
        $sw.Stop()
        $tps = if ($r.eval_duration) { [math]::Round($r.eval_count / ($r.eval_duration / 1e9), 1) } else { 0 }
        $ps = (& $OllamaExe ps | Select-Object -Last 1) -replace '\s+', ' '
        Write-Ok ("{0,-22} {1,5} ток/с | токенов {2}, загрузка {3:N1} с, всего {4:N1} с" -f $t.model, $tps, $r.eval_count, ($r.load_duration / 1e9), $sw.Elapsed.TotalSeconds)
        Write-Info "ps: $($ps.Trim())"
    } catch {
        Write-Err "$($t.model): $($_.Exception.Message)"
    }
}

if (-not $SkipEmbed -and ($installed -match 'bge-m3')) {
    Write-Title 'Эмбеддинги bge-m3 (батч 16 коротких чанков и 1 длинный текст)'
    $chunk = 'Фрагмент документа про векторный поиск и реранжирование результатов. ' * 6
    $batch = @(1..16 | ForEach-Object { "$chunk Вариант $_." })
    $body = @{ model = 'bge-m3'; input = $batch; keep_alive = '2m' }
    $null = Post-Json "$OllamaUrl/api/embed" $body 300            # прогрев/загрузка модели
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $e = Post-Json "$OllamaUrl/api/embed" $body 300
    $sw.Stop()
    $tps = [math]::Round((16 * 60) / $sw.Elapsed.TotalSeconds)
    Write-Ok ("bge-m3: батч 16x~60 ток за {0:N2} с (~{1} ток/с), dim={2}" -f $sw.Elapsed.TotalSeconds, $tps, $e.embeddings[0].Count)
    $ps = (& $OllamaExe ps | Select-Object -Last 1) -replace '\s+', ' '
    Write-Info "ps: $($ps.Trim())"
}

# Выгружаем модели, чтобы не занимали VRAM (например, перед запуском реранкера)
foreach ($m in @('qwen2.5:7b-instruct', 'qwen3:4b', 't-lite-it-2.1', 'bge-m3')) {
    try { Post-Json "$OllamaUrl/api/generate" @{ model = $m; keep_alive = 0 } 15 | Out-Null } catch {}
}
Write-Info 'Модели выгружены из памяти (keep_alive=0).'

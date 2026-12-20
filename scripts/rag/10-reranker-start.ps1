# 10-reranker-start.ps1 — запуск реранкера bge-reranker-v2-m3 на llama-server (из комплекта Ollama).
# Реранкер живёт на http://127.0.0.1:8081 (эндпоинты /rerank, /v1/rerank, /health).
# GPU-режим: ~0.6–1.1 ГБ VRAM, 25 пар (вопрос+документ) ~ за 1 с.
# ВАЖНО: на 6 ГБ VRAM реранкер и 7B-LLM одновременно не помещаются — с 7B используйте -CpuOnly
# (на i5-12400F 25 пар ~ 7–8 с, VRAM не занимает), с qwen3:4b реранкер можно держать на GPU.
# GPU-бэкенд Ollama (ggml-cuda.dll) подхватывается только при рабочей папке lib\ollama\cuda_v13 — скрипт это делает сам.
# Параметры: -CpuOnly, -Port 8081, -GpuLayers 99, -Ctx 8192, -Threads 4, -WaitSec 120.
param([switch]$CpuOnly, [int]$Port = 8081, [int]$GpuLayers = 99, [int]$Ctx = 8192, [int]$Threads = 4, [int]$WaitSec = 120)
. "$PSScriptRoot\_common.ps1"

Write-Title 'Реранкер bge-reranker-v2-m3: запуск'
if (-not (Test-Path $RerankerModel)) { Write-Err "не найден GGUF: $RerankerModel"; exit 1 }
if (-not (Test-Path $LlamaServer)) { Write-Err "не найден llama-server: $LlamaServer"; exit 1 }

$url = "http://127.0.0.1:$Port"
if (Test-Http "$url/health") { Write-Ok "реранкер уже запущен на $url"; exit 0 }

$ollamaLib = Split-Path -Parent $LlamaServer          # ...\Programs\Ollama\lib\ollama
$cudaDir = Join-Path $ollamaLib 'cuda_v13'
if ($CpuOnly) {
    $workDir = $ollamaLib; $ngl = 0
    Write-Info 'режим: CPU (-ngl 0), VRAM не используется'
} else {
    if (Test-Path (Join-Path $cudaDir 'ggml-cuda.dll')) { $workDir = $cudaDir } else { $workDir = $ollamaLib; Write-Warn 'не найден cuda_v13\ggml-cuda.dll — запуск без GPU-бэкенда' }
    $ngl = $GpuLayers
    Write-Info "режим: GPU (-ngl $ngl), бэкенд: $workDir"
}

$logFile = Join-Path $LogsDir 'reranker.log'
if (Test-Path $logFile) { Remove-Item $logFile -Force -ErrorAction SilentlyContinue }

$argList = @(
    '--model', "`"$RerankerModel`"",
    '--reranking',
    '--pooling', 'rank',
    '--host', '127.0.0.1',
    '--port', "$Port",
    '-ngl', "$ngl",
    '-c', "$Ctx",
    '-b', '512',
    '-ub', '512',
    '-t', "$Threads",
    '--alias', 'bge-reranker-v2-m3',
    '--log-file', "`"$logFile`"",
    '-lv', '3'
)
# Запуск через WMI Win32_Process.Create: процесс не наследует дескрипторы консоли/пайпа PowerShell
# (скрипт можно безопасно вызывать из пайплайна и он не «висит»).
$cmdLine = '"' + $LlamaServer + '" ' + ($argList -join ' ')
$procId = $null
try {
    $res = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $cmdLine; CurrentDirectory = $workDir } -ErrorAction Stop
    if ($res.ReturnValue -eq 0) { $procId = [int]$res.ProcessId }
    else { Write-Warn "Win32_Process.Create вернул код $($res.ReturnValue), пробую Start-Process" }
} catch { Write-Warn "WMI-запуск не удался ($($_.Exception.Message)), пробую Start-Process" }

if (-not $procId) {
    $p = Start-Process -FilePath $LlamaServer -ArgumentList $argList -WorkingDirectory $workDir -PassThru -WindowStyle Hidden
    $procId = $p.Id
}
Set-Content -Path $RerankerPid -Value $procId -Encoding ASCII
Write-Info "PID $procId, лог: $logFile"

if (Wait-Http "$url/health" $WaitSec) {
    $modeOk = $true
    if (-not $CpuOnly) {
        Start-Sleep -Milliseconds 300
        $logText = Get-Content $logFile -Raw -ErrorAction SilentlyContinue
        if ($logText -match 'no usable GPU found') { Write-Warn 'llama-server сообщил «no usable GPU found» — проверьте бэкенд cuda_v13'; $modeOk = $false }
        elseif ($logText -match 'CUDA0') { Write-Info 'бэкенд CUDA0 активен' }
    }
    Write-Ok "реранкер готов: $url (модель bge-reranker-v2-m3)"
    $smi = Get-Command nvidia-smi -ErrorAction SilentlyContinue
    if ($smi) { Write-Info ("GPU: " + (& $smi.Source --query-gpu=memory.used,memory.free,temperature.gpu --format=csv,noheader)) }
    Write-Info 'Проверка: 12-reranker-test.ps1   Остановка: 11-reranker-stop.ps1'
    if (-not $modeOk) { exit 1 }
} else {
    Write-Err "реранкер не поднялся за $WaitSec с — последние строки лога:"
    if (Test-Path $logFile) { Get-Content $logFile -Tail 20 | ForEach-Object { Write-Info $_ } }
    exit 1
}

# Общие пути и функции для скриптов RAG. Подключается через ". "$PSScriptRoot\_common.ps1"
# Совместимость: Windows PowerShell 5.1 и PowerShell 7.

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [Text.Encoding]::UTF8

# --- Пути ---
$RepoRoot       = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$RagRoot        = if ($env:RAG_ROOT) { $env:RAG_ROOT } else { Join-Path $env:USERPROFILE 'rag' }           # рабочая папка RAG (модели, данные, логи)
$QdrantCompose  = Join-Path $RepoRoot 'deploy\rag\qdrant\docker-compose.yml'
$QdrantConfig   = Join-Path $RepoRoot 'deploy\rag\qdrant\production.yaml'
$QdrantSnapshots= Join-Path $RagRoot 'qdrant\snapshots'
$QdrantBackups  = Join-Path $RagRoot 'qdrant\backups'
$QdrantLogs     = Join-Path $RagRoot 'qdrant\logs'
$LogsDir        = Join-Path $RagRoot 'logs'
$RunDir         = Join-Path $RagRoot 'run'
$ModelsDir      = Join-Path $RagRoot 'models'

$OllamaDir      = Join-Path $env:LOCALAPPDATA 'Programs\Ollama'
$OllamaApp      = Join-Path $OllamaDir 'ollama app.exe'
$OllamaExe      = Join-Path $OllamaDir 'ollama.exe'
$LlamaServer    = Join-Path $OllamaDir 'lib\ollama\llama-server.exe'
$OllamaUrl      = 'http://127.0.0.1:11434'

$RerankerModel  = Join-Path $ModelsDir 'bge-reranker-v2-m3\bge-reranker-v2-m3-Q8_0.gguf'
$RerankerUrl    = 'http://127.0.0.1:8081'
$RerankerPid    = Join-Path $RunDir 'reranker.pid'

$QdrantUrl      = 'http://127.0.0.1:6333'
$DockerExe      = 'C:\Program Files\Docker\Docker\resources\bin\docker.exe'

# CLI Ollama всегда ходит на loopback
$env:OLLAMA_HOST = '127.0.0.1:11434'

foreach ($d in @($LogsDir, $RunDir, $QdrantSnapshots, $QdrantBackups, $QdrantLogs)) {
    if (-not (Test-Path $d)) { New-Item -ItemType Directory -Force -Path $d | Out-Null }
}

# --- Вывод ---
function Write-Title([string]$Text) {
    Write-Host ""
    Write-Host ("=== " + $Text + " ===") -ForegroundColor Cyan
}
function Write-Ok([string]$Text)   { Write-Host ("  [OK] " + $Text) -ForegroundColor Green }
function Write-Info([string]$Text) { Write-Host ("  " + $Text) }
function Write-Warn([string]$Text) { Write-Host ("  [!] " + $Text) -ForegroundColor Yellow }
function Write-Err([string]$Text)  { Write-Host ("  [ОШИБКА] " + $Text) -ForegroundColor Red }

# --- HTTP ---
function Test-Http([string]$Url, [int]$TimeoutSec = 3) {
    try {
        $r = Invoke-WebRequest -Uri $Url -TimeoutSec $TimeoutSec -UseBasicParsing -ErrorAction Stop
        return ($r.StatusCode -ge 200 -and $r.StatusCode -lt 300)
    } catch { return $false }
}

function Wait-Http([string]$Url, [int]$TimeoutSec = 60, [string]$What = '') {
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    while ((Get-Date) -lt $deadline) {
        if (Test-Http $Url 2) { return $true }
        Start-Sleep -Milliseconds 700
    }
    return $false
}

function Get-Json([string]$Url, [int]$TimeoutSec = 10) {
    Invoke-RestMethod -Uri $Url -TimeoutSec $TimeoutSec -UseBasicParsing
}

function Post-Json([string]$Url, $Body, [int]$TimeoutSec = 600, [string]$Method = 'Post') {
    if ($null -eq $Body) { return Invoke-RestMethod -Uri $Url -Method $Method -TimeoutSec $TimeoutSec -UseBasicParsing }  # POST без тела (например, создание снапшота)
    $json = if ($Body -is [string]) { $Body } else { $Body | ConvertTo-Json -Depth 12 }
    $bytes = [Text.Encoding]::UTF8.GetBytes($json)
    Invoke-RestMethod -Uri $Url -Method $Method -ContentType 'application/json; charset=utf-8' -Body $bytes -TimeoutSec $TimeoutSec -UseBasicParsing
}

function Import-OllamaUserEnv {
    # Подтягивает актуальные OLLAMA_* из реестра (Machine + User) в текущий процесс,
    # чтобы Ollama, запущенная из скрипта в «старой» сессии PowerShell, получила новые настройки.
    foreach ($scope in @('Machine', 'User')) {
        $vars = [Environment]::GetEnvironmentVariables($scope)
        foreach ($k in $vars.Keys) {
            if ($k -like 'OLLAMA_*') { Set-Item -Path "Env:$k" -Value $vars[$k] }
        }
    }
    $env:OLLAMA_HOST = '127.0.0.1:11434'
}

function Get-DockerCmd {
    if (Get-Command docker -ErrorAction SilentlyContinue) { return 'docker' }
    if (Test-Path $DockerExe) { return $DockerExe }
    return $null
}

function Test-DockerRunning {
    $d = Get-DockerCmd
    if (-not $d) { return $false }
    try { & $d info --format '{{.ServerVersion}}' 2>$null | Out-Null; return ($LASTEXITCODE -eq 0) } catch { return $false }
}

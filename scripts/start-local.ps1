param(
    [switch]$WithDocs,
    [switch]$WithRag,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot/.."
try {
    foreach ($path in @(
        '../geocontext-fronted/compose.yaml',
        '../geocontext-fronted/Dockerfile',
        '../cybercore-agents/compose.yaml',
        '../cybercore-agents/.local/agent1.txt',
        '../cybercore-agents/.local/agent2.txt'
    )) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "Missing $path. See README.md for first-time setup."
        }
    }

    & "$PSScriptRoot/ensure-network.ps1"
    $networks = docker network ls --format '{{.Name}}'
    if ($LASTEXITCODE) { throw 'Cannot list Docker networks' }
    if ($networks -notcontains 'cybercore-agents-net') {
        docker network create cybercore-agents-net | Out-Null
        if ($LASTEXITCODE) { throw 'Cannot create cybercore-agents-net' }
    }

    if ($WithRag) {
        $secret = (Resolve-Path '../cybercore-agents/.local').Path + '\rag_scope_secret'
        if (!(Test-Path -LiteralPath $secret -PathType Leaf)) {
            $bytes = [Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
            [IO.File]::WriteAllText($secret, [Convert]::ToHexString($bytes))
        }
        $env:RAG_SCOPE_SECRET_FILE = $secret
        $env:RAG_ENABLED = 'true'
    }

    Write-Host 'Starting cybercore-agents...'
    docker compose -f '../cybercore-agents/compose.yaml' up -d --no-build --wait --wait-timeout 180
    if ($LASTEXITCODE) { throw 'Cannot start cybercore-agents. Check its Docker images and volumes.' }

    $profiles = @()
    if ($WithDocs) { $profiles += '--profile', 'docs' }
    if ($WithRag) { $profiles += '--profile', 'rag' }
    $buildArgs = @()
    if (!$NoBuild) { $buildArgs += '--build' }
    docker compose @profiles up -d @buildArgs --wait --wait-timeout 300
    if ($LASTEXITCODE) { throw 'Check scripts/diagnose.ps1 or retry without -NoBuild.' }

    Write-Host 'https://geocontext.localhost'
    if ($WithDocs) { Write-Host 'https://docs.geocontext.localhost' }
} finally {
    Pop-Location
}

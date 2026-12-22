param(
    [switch]$WithDocs,
    [switch]$WithRag,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$previousFrontend = $env:GEO_FRONTEND_CONTEXT
$previousRag = $env:RAG_ENABLED
$previousSecret = $env:RAG_SCOPE_SECRET_FILE
Push-Location "$PSScriptRoot/.."
try {
    if (!$env:GEO_FRONTEND_CONTEXT -and !(Test-Path '../geocontext-fronted/Dockerfile') -and
        (Test-Path '../GeoContext-Frontend/Dockerfile')) {
        $env:GEO_FRONTEND_CONTEXT = '../GeoContext-Frontend'
    }
    $frontend = if ($env:GEO_FRONTEND_CONTEXT) { $env:GEO_FRONTEND_CONTEXT } else { '../geocontext-fronted' }
    foreach ($path in @(
        "$frontend/compose.yaml",
        "$frontend/Dockerfile",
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

    $volumes = docker volume ls --format '{{.Name}}'
    if ($LASTEXITCODE) { throw 'Cannot list Docker volumes' }
    if ($volumes -notcontains 'cybercore-gateway-tls') {
        docker volume create cybercore-gateway-tls | Out-Null
        if ($LASTEXITCODE) { throw 'Cannot create gateway TLS volume' }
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

    New-Item -ItemType Directory -Force -Path .local | Out-Null
    docker compose cp gateway:/data/caddy/pki/authorities/local/root.crt .local/root.crt
    if ($LASTEXITCODE) { throw 'Cannot export gateway CA certificate' }

    Write-Host 'https://geocontext.localhost'
    if ($WithDocs) { Write-Host 'https://docs.geocontext.localhost' }
} finally {
    $env:GEO_FRONTEND_CONTEXT = $previousFrontend
    $env:RAG_ENABLED = $previousRag
    $env:RAG_SCOPE_SECRET_FILE = $previousSecret
    Pop-Location
}

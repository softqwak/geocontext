param(
    [switch]$WithDocs,
    [switch]$WithRag,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot/.."
try {
    foreach ($path in @(
        '../cybercore-gateway/compose.yaml',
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

    foreach ($project in 'cybercore-gateway', 'cybercore-agents') {
        Write-Host "Starting $project..."
        docker compose -f "../$project/compose.yaml" up -d --no-build --wait --wait-timeout 180
        if ($LASTEXITCODE) { throw "Cannot start $project. Check its Docker images and volumes." }
    }

    if ($NoBuild) {
        $services = @('geocontext')
        if ($WithDocs) { $services += 'docs' }
        if ($WithRag) { $services += 'rag', 'qdrant' }
        $profileArgs = @()
        if ($WithRag) { $profileArgs += '--profile', 'rag' }
        docker compose @profileArgs up -d --no-build --wait --wait-timeout 180 @services
        if ($LASTEXITCODE) { throw 'Check scripts/diagnose.ps1 or retry without -NoBuild.' }
        Write-Host 'https://geocontext.localhost/health'
        if ($WithDocs) { Write-Host 'https://docs.geocontext.localhost' }
    } else {
        if ($WithRag) {
            docker compose --profile rag up -d --build --wait --wait-timeout 180 geocontext rag qdrant
            if ($LASTEXITCODE) { throw 'Run scripts/diagnose.ps1' }
        } else {
            & "$PSScriptRoot/start.ps1"
        }
        if ($WithDocs) { & "$PSScriptRoot/build-api-docs.ps1" }
    }
} finally {
    Pop-Location
}

param(
    [switch]$WithDocs,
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

    foreach ($project in 'cybercore-gateway', 'cybercore-agents') {
        Write-Host "Starting $project..."
        docker compose -f "../$project/compose.yaml" up -d --no-build --wait --wait-timeout 180
        if ($LASTEXITCODE) { throw "Cannot start $project. Check its Docker images and volumes." }
    }

    if ($NoBuild) {
        $services = @('geocontext')
        if ($WithDocs) { $services += 'docs' }
        docker compose up -d --no-build --wait --wait-timeout 180 @services
        if ($LASTEXITCODE) { throw 'Check scripts/diagnose.ps1 or retry without -NoBuild.' }
        Write-Host 'https://geocontext.localhost'
        if ($WithDocs) { Write-Host 'https://docs.geocontext.localhost' }
    } else {
        & "$PSScriptRoot/start.ps1"
        if ($WithDocs) { & "$PSScriptRoot/build-api-docs.ps1" }
    }
} finally {
    Pop-Location
}

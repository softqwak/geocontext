$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot/.."
try {
    & "$PSScriptRoot/ensure-network.ps1"
    docker compose --profile docs build docs
    if ($LASTEXITCODE) { throw 'DocFX build failed' }
    docker compose --profile docs up -d --wait docs
    if ($LASTEXITCODE) { throw 'Docs service unavailable' }
    Write-Host 'https://docs.geocontext.localhost:9443'
} finally { Pop-Location }

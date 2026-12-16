$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot/.."
try {
    docker compose --profile docs build docs
    if ($LASTEXITCODE) { throw 'DocFX build failed' }
    docker compose --profile docs up -d --wait docs gateway
    if ($LASTEXITCODE) { throw 'Docs service unavailable' }
    Write-Host 'https://docs.geocontext.localhost'
} finally { Pop-Location }

$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."
& "$PSScriptRoot/ensure-network.ps1"
docker compose up -d --build --wait --wait-timeout 180 geocontext
if ($LASTEXITCODE) { throw 'Run scripts/diagnose.ps1' }
Write-Host 'https://geocontext.localhost/health (requires the running geocontext gateway)'

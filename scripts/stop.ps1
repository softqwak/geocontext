Set-Location "$PSScriptRoot/.."
docker compose --profile demo --profile docs down
exit $LASTEXITCODE

Set-Location "$PSScriptRoot/.."
docker compose --profile demo down
exit $LASTEXITCODE

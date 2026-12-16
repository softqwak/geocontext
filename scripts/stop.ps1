Set-Location "$PSScriptRoot/.."
docker compose --profile docs down
exit $LASTEXITCODE

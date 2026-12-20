param([switch]$Initialize)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
New-Item .local -ItemType Directory -Force | Out-Null
$ErrorActionPreference = 'Stop'
foreach ($network in @('cybercore-apps-net','cybercore-agents-net')) {
    $networks = docker network ls --format '{{.Name}}'
    if ($LASTEXITCODE) { throw 'Start Docker Desktop first' }
    if ($networks -notcontains $network) {
        docker network create $network | Out-Null
        if ($LASTEXITCODE) { throw "Cannot create $network" }
    }
}
if ($Initialize) {
    docker volume create cybercore-gateway-tls | Out-Null
    if ($LASTEXITCODE) { throw 'Cannot provision gateway storage' }
}
docker compose up -d --wait --wait-timeout 180
if ($LASTEXITCODE) { throw 'Check docker compose ps -a' }
docker compose cp gateway:/data/caddy/pki/authorities/local/root.crt .local/root.crt
if ($LASTEXITCODE) { throw 'Cannot export public certificate' }

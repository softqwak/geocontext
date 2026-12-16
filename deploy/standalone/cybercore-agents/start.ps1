param([switch]$Initialize)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
New-Item .local -ItemType Directory -Force | Out-Null
$ErrorActionPreference = 'Stop'
foreach ($network in @('cybercore-agents-net')) {
    $networks = docker network ls --format '{{.Name}}'
    if ($LASTEXITCODE) { throw 'Start Docker Desktop first' }
    if ($networks -notcontains $network) {
        docker network create $network | Out-Null
        if ($LASTEXITCODE) { throw "Cannot create $network" }
    }
}
if ($Initialize) {
    $volumes = docker volume ls --format '{{.Name}}'
    if ($LASTEXITCODE) { throw 'Cannot list volumes' }
    foreach ($n in 1,2) {
        if ($volumes -contains "cybercore-agent$n-data" -or (Test-Path ".local/agent$n.txt")) {
            throw 'Existing state. Run without -Initialize.'
        }
    }
    foreach ($n in 1,2) {
        $bytes = New-Object byte[] 24
        [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
        Set-Content ".local/agent$n.txt" ([Convert]::ToBase64String($bytes)) -Encoding Ascii -NoNewline
        docker volume create "cybercore-agent$n-data" | Out-Null
        if ($LASTEXITCODE) { throw 'Cannot provision storage' }
    }
}
foreach ($n in 1,2) {
    if (!(Get-Content ".local/agent$n.txt" -Raw).Trim()) { throw 'Missing password' }
}
docker compose up -d --build --wait --wait-timeout 180
if ($LASTEXITCODE) { throw 'Check docker compose ps -a' }

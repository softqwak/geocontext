$ErrorActionPreference = 'Stop'
foreach ($network in @('cybercore-edge-net','cybercore-local-net')) {
    $networks = docker network ls --format '{{.Name}}'
    if ($LASTEXITCODE) { throw 'Start Docker Desktop first' }
    if ($networks -notcontains $network) {
        docker network create $network | Out-Null
        if ($LASTEXITCODE) { throw "Cannot create $network" }
    }
}

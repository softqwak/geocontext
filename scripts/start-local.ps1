param(
    [switch]$WithDocs,
    [switch]$WithRag,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$previousFrontend = $env:GEO_FRONTEND_CONTEXT
$previousRag = $env:RAG_ENABLED
$previousSecret = $env:RAG_SCOPE_SECRET_FILE
Push-Location "$PSScriptRoot/.."
try {
    if (!$env:GEO_FRONTEND_CONTEXT) {
        foreach ($candidate in @('../geocontext-fronted', '../geocontext-frontend', '../GeoContext-Frontend')) {
            if (Test-Path (Join-Path $candidate 'Dockerfile') -PathType Leaf) {
                $env:GEO_FRONTEND_CONTEXT = $candidate
                break
            }
        }
    }
    $frontend = if ($env:GEO_FRONTEND_CONTEXT) { $env:GEO_FRONTEND_CONTEXT } else { '../geocontext-fronted' }
    foreach ($path in @("$frontend/compose.yaml", "$frontend/Dockerfile")) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "Missing $path. Set GEO_FRONTEND_CONTEXT to the geocontext-fronted checkout."
        }
    }

    & "$PSScriptRoot/ensure-network.ps1"

    $volumes = docker volume ls --format '{{.Name}}'
    if ($LASTEXITCODE) { throw 'Cannot list Docker volumes' }
    if ($volumes -notcontains 'cybercore-gateway-tls') {
        docker volume create cybercore-gateway-tls | Out-Null
        if ($LASTEXITCODE) { throw 'Cannot create gateway TLS volume' }
    }

    if ($WithRag) {
        $localDir = Join-Path (Get-Location) '.local'
        New-Item -ItemType Directory -Force -Path $localDir | Out-Null
        $secret = Join-Path $localDir 'rag_scope_secret'
        if (!(Test-Path -LiteralPath $secret -PathType Leaf)) {
            $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
            try {
                $bytes = New-Object byte[] 32
                $rng.GetBytes($bytes)
                $hex = -join ($bytes | ForEach-Object { $_.ToString('x2') })
                [IO.File]::WriteAllText($secret, $hex)
            } finally {
                $rng.Dispose()
            }
        }
        $env:RAG_SCOPE_SECRET_FILE = $secret
        $env:RAG_ENABLED = 'true'
    }

    $profiles = @()
    if ($WithDocs) { $profiles += '--profile', 'docs' }
    if ($WithRag) { $profiles += '--profile', 'rag' }
    $buildArgs = @()
    if (!$NoBuild) { $buildArgs += '--build' }
    docker compose @profiles up -d @buildArgs --wait --wait-timeout 300
    if ($LASTEXITCODE) { throw 'Check scripts/diagnose.ps1 or retry without -NoBuild.' }

    New-Item -ItemType Directory -Force -Path .local | Out-Null
    docker compose cp gateway:/data/caddy/pki/authorities/local/root.crt .local/root.crt
    if ($LASTEXITCODE) { throw 'Cannot export gateway CA certificate' }

    Write-Host 'https://geocontext.localhost'
    if ($WithDocs) { Write-Host 'https://docs.geocontext.localhost' }
} finally {
    $env:GEO_FRONTEND_CONTEXT = $previousFrontend
    $env:RAG_ENABLED = $previousRag
    $env:RAG_SCOPE_SECRET_FILE = $previousSecret
    Pop-Location
}

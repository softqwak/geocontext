param([switch]$Standalone)
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."
docker version --format '{{.Server.Version}}'
if ($LASTEXITCODE) { throw 'Start Docker Desktop first' }
New-Item .local -ItemType Directory -Force | Out-Null
if (!(Test-Path .env)) { Copy-Item .env.example .env }
$profileArgs = @()
if (!$Standalone) {
    $profileArgs = @('--profile','demo')
    foreach ($n in 1,2) {
        $path = ".local/agent$n.txt"
        if (!(Test-Path $path)) {
            $bytes = New-Object byte[] 24
            [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
            Set-Content $path ([Convert]::ToBase64String($bytes)) -Encoding Ascii -NoNewline
        }
        if (!(Get-Content $path -Raw).Trim()) { throw "Empty secret $path" }
    }
}
docker compose @profileArgs up -d --build --wait --wait-timeout 180
if ($LASTEXITCODE) { throw 'Run scripts/diagnose.ps1' }
docker compose cp gateway:/data/caddy/pki/authorities/local/root.crt .local/root.crt
if ($LASTEXITCODE) { throw 'Could not export public certificate' }
Write-Host 'https://geocontext.localhost  |  CA: .local/root.crt'

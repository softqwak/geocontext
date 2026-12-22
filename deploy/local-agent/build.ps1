# Build LocalAgent.exe (Windows x64, self-contained single-file).
# Run from the geocontext repository root:
#   powershell -ExecutionPolicy Bypass -File deploy\local-agent\build.ps1
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$root = (Resolve-Path (Join-Path $here '..\..')).Path
$output = Join-Path $root 'artifacts\local-agent\win-x64'

dotnet publish (Join-Path $here 'LocalAgent.csproj') `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:PublishReadyToRun=false `
    -p:DebugType=None -p:DebugSymbols=false `
    -o $output
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$exe = Join-Path $output 'LocalAgent.exe'
$hash = (Get-FileHash $exe -Algorithm SHA256).Hash.ToLowerInvariant()
$line = "$hash  LocalAgent.exe"
[System.IO.File]::WriteAllText((Join-Path $output 'LocalAgent.exe.sha256'), $line + "`n", (New-Object System.Text.ASCIIEncoding))
Write-Host ("Built: " + $exe)
Write-Host ("SHA-256: " + $hash)

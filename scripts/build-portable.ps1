[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [string]$AgentPath = '',
    [string]$OutputDirectory = '',
    [switch]$NoArchive
)

$ErrorActionPreference = 'Stop'
$Repo = Split-Path -Parent $PSScriptRoot
if (-not $AgentPath) { $AgentPath = Join-Path (Split-Path -Parent $Repo) 'cybercore-agent' }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $Repo 'artifacts\portable' }
$AgentPath = [System.IO.Path]::GetFullPath($AgentPath)
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Для сборки архива нужен .NET SDK 10.'
}
$apiProject = Join-Path $AgentPath 'Src\CyberCore.API\CyberCore.API.csproj'
$blazorProject = Join-Path $AgentPath 'Src\CyberCore.Blazor\CyberCore.Blazor.csproj'
foreach ($path in @($apiProject, $blazorProject)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw ('Не найден проект агента: ' + $path + '. Укажите -AgentPath к репозиторию cybercore-agent.')
    }
}

[xml]$props = Get-Content -Raw -Encoding UTF8 (Join-Path $Repo 'Directory.Build.props')
$version = [string]$props.Project.PropertyGroup.Version
if (-not $version) { throw 'Не указана версия в Directory.Build.props.' }

$name = 'geocontext-' + $version + '-' + $Runtime
$stage = Join-Path $OutputDirectory $name
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null

$geoOut = Join-Path $stage 'app\geocontext'
$agentOut = Join-Path $stage 'app\agent'
New-Item -ItemType Directory -Force -Path $geoOut, $agentOut | Out-Null

Write-Host 'Публикация Геоконтекста (self-contained)...'
& dotnet publish (Join-Path $Repo 'src\GeoContext.Web\GeoContext.Web.csproj') -c $Configuration -r $Runtime `
    --self-contained true -p:DebugType=None -p:DebugSymbols=false -o $geoOut
if ($LASTEXITCODE) { throw 'Не удалось опубликовать Геоконтекст.' }

Write-Host 'Публикация cybercore-agent (self-contained)...'
& dotnet publish $apiProject -c $Configuration -r $Runtime `
    --self-contained true -p:DebugType=None -p:DebugSymbols=false -o $agentOut
if ($LASTEXITCODE) { throw 'Не удалось опубликовать cybercore-agent.' }

Write-Host 'Публикация интерфейса cybercore-agent (Blazor WASM)...'
$blazorOut = Join-Path $OutputDirectory ($name + '-blazor')
if (Test-Path -LiteralPath $blazorOut) { Remove-Item -LiteralPath $blazorOut -Recurse -Force }
& dotnet publish $blazorProject -c $Configuration -o $blazorOut
if ($LASTEXITCODE) { throw 'Не удалось опубликовать интерфейс cybercore-agent.' }
$blazorWww = Join-Path $blazorOut 'wwwroot'
if (-not (Test-Path -LiteralPath $blazorWww -PathType Container)) {
    throw 'В публикации Blazor не найден каталог wwwroot.'
}
$agentWww = Join-Path $agentOut 'wwwroot'
New-Item -ItemType Directory -Force -Path $agentWww | Out-Null
Copy-Item -Path (Join-Path $blazorWww '*') -Destination $agentWww -Recurse -Force
Remove-Item -LiteralPath $blazorOut -Recurse -Force

$portable = Join-Path $Repo 'deploy\portable\windows'
foreach ($file in @('Start.cmd', 'Stop.cmd', 'start-portable.ps1', 'stop-portable.ps1', 'README.txt')) {
    Copy-Item -LiteralPath (Join-Path $portable $file) -Destination (Join-Path $stage $file) -Force
}
foreach ($file in @('LICENSE', 'THIRD-PARTY-NOTICES.md')) {
    Copy-Item -LiteralPath (Join-Path $Repo $file) -Destination (Join-Path $stage $file) -Force
}

if (-not $NoArchive) {
    $archive = Join-Path $OutputDirectory ($name + '.zip')
    if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive -Force }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $stage, $archive, [System.IO.Compression.CompressionLevel]::Optimal, $true)
    Write-Host ('Готово: ' + $archive)
} else {
    Write-Host ('Готово: ' + $stage)
}

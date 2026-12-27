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

Write-Host 'Публикация Геоконтекста...'
& dotnet publish (Join-Path $Repo 'src\GeoContext.Web\GeoContext.Web.csproj') -c $Configuration -r $Runtime `
    --self-contained false -p:DebugType=None -p:DebugSymbols=false -o $geoOut
if ($LASTEXITCODE) { throw 'Не удалось опубликовать Геоконтекст.' }

$layersOut = Join-Path $stage 'app\layers'
& dotnet publish (Join-Path $Repo 'tools\GeoContext.Layers') -c $Configuration -r $Runtime --self-contained false -o $layersOut
if ($LASTEXITCODE) { throw 'Не удалось опубликовать инструменты слоёв.' }

Write-Host 'Публикация cybercore-agent...'
& dotnet publish $apiProject -c $Configuration -r $Runtime `
    --self-contained false -p:DebugType=None -p:DebugSymbols=false -o $agentOut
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

# Сервер отдаёт исходные файлы и сжимает ответы сам; готовые .br/.gz и карты источников не нужны.
Get-ChildItem -LiteralPath $agentWww -Recurse -File | Where-Object { $_.Extension -in '.br', '.gz', '.map' } |
    Remove-Item -Force
foreach ($dir in @($geoOut, $agentOut)) {
    Get-ChildItem -LiteralPath $dir -Recurse -File -Filter '*.xml' | Remove-Item -Force
}

Write-Host 'Добавление общего runtime .NET...'
$dotnetExe = (Get-Command dotnet).Source
$dotnetRoot = Split-Path -Parent $dotnetExe
$netCoreRoot = Join-Path $dotnetRoot 'shared\Microsoft.NETCore.App'
$aspNetRoot = Join-Path $dotnetRoot 'shared\Microsoft.AspNetCore.App'
$fxrRoot = Join-Path $dotnetRoot 'host\fxr'
if (-not (Test-Path -LiteralPath $netCoreRoot -PathType Container) -or
    -not (Test-Path -LiteralPath $aspNetRoot -PathType Container) -or
    -not (Test-Path -LiteralPath $fxrRoot -PathType Container)) {
    throw ('Не найдены установленные runtime .NET в ' + $dotnetRoot + '. Нужен .NET 10 SDK/runtime.')
}
$netCoreVersions = @(Get-ChildItem -LiteralPath $netCoreRoot -Directory | Where-Object { $_.Name -match '^10\.' } | ForEach-Object { $_.Name })
$aspNetVersions = @(Get-ChildItem -LiteralPath $aspNetRoot -Directory | Where-Object { $_.Name -match '^10\.' } | ForEach-Object { $_.Name })
$fxrVersions = @(Get-ChildItem -LiteralPath $fxrRoot -Directory | Where-Object { $_.Name -match '^10\.' } | ForEach-Object { $_.Name })
$runtimeVersion = $netCoreVersions | Where-Object { $aspNetVersions -contains $_ -and $fxrVersions -contains $_ } |
    Sort-Object { [version]$_ } -Descending | Select-Object -First 1
if (-not $runtimeVersion) {
    throw ('Не найден общий runtime 10.x для NETCore, AspNetCore и hostfxr в ' + $dotnetRoot + '.')
}
$runtimeOut = Join-Path $stage 'runtime'
New-Item -ItemType Directory -Force -Path $runtimeOut | Out-Null
Copy-Item -LiteralPath $dotnetExe -Destination (Join-Path $runtimeOut 'dotnet.exe') -Force
foreach ($licenseName in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
    $licensePath = Join-Path $dotnetRoot $licenseName
    if (Test-Path -LiteralPath $licensePath -PathType Leaf) {
        Copy-Item -LiteralPath $licensePath -Destination (Join-Path $runtimeOut $licenseName) -Force
    }
}
$fxrDest = Join-Path $runtimeOut ('host\fxr\' + $runtimeVersion)
New-Item -ItemType Directory -Force -Path $fxrDest | Out-Null
Copy-Item -Path (Join-Path (Join-Path $fxrRoot $runtimeVersion) '*') -Destination $fxrDest -Recurse -Force
foreach ($framework in @('Microsoft.NETCore.App', 'Microsoft.AspNetCore.App')) {
    $source = Join-Path (Join-Path (Join-Path $dotnetRoot 'shared') $framework) $runtimeVersion
    $destination = Join-Path (Join-Path (Join-Path $runtimeOut 'shared') $framework) $runtimeVersion
    New-Item -ItemType Directory -Force -Path $destination | Out-Null
    Copy-Item -Path (Join-Path $source '*') -Destination $destination -Recurse -Force
}
# Файлы отладчика и создания дампа для обычной работы сервера не нужны.
Get-ChildItem -LiteralPath (Join-Path $runtimeOut 'shared') -Recurse -File |
    Where-Object { $_.Name -match '^(mscordaccore.*\.dll|mscordbi\.dll|Microsoft\.DiaSymReader\.Native\.amd64\.dll|createdump\.exe)$' } |
    Remove-Item -Force
Write-Host ('Runtime .NET ' + $runtimeVersion + ' добавлен один раз для обоих приложений.')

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

$ErrorActionPreference = 'Stop'
$Root = $PSScriptRoot
$RunDir = Join-Path $Root 'data\run'
$DotnetExe = Join-Path $Root 'runtime\dotnet.exe'
$items = @(
    @{ Pid = Join-Path $RunDir 'geocontext.pid'; Exe = $DotnetExe; Name = 'Геоконтекст' },
    @{ Pid = Join-Path $RunDir 'agent.pid'; Exe = $DotnetExe; Name = 'Агент' }
)
foreach ($item in $items) {
    if (-not (Test-Path -LiteralPath $item.Pid -PathType Leaf)) { continue }
    $text = ([System.IO.File]::ReadAllText($item.Pid)).Trim()
    $processId = 0
    if ([int]::TryParse($text, [ref]$processId) -and $processId -gt 0) {
        $process = Get-Process -Id $processId -ErrorAction SilentlyContinue
        if ($process) {
            $same = $false
            try {
                $same = $process.Path -and ([System.IO.Path]::GetFullPath($process.Path) -ieq [System.IO.Path]::GetFullPath($item.Exe))
            } catch { }
            if ($same) {
                Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
                Write-Host ($item.Name + ' остановлен.')
            }
        }
    }
    Remove-Item -LiteralPath $item.Pid -Force -ErrorAction SilentlyContinue
}

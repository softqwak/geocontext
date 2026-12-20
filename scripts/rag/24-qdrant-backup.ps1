# 24-qdrant-backup.ps1 — бэкап Qdrant: снапшоты коллекций (или всего хранилища) + manifest.json с SHA256.
# Копии складываются в C:\Users\valya\rag\qdrant\backups\<ГГГГММДД-ЧЧММСС>\ ; старые наборы сверх -Keep удаляются.
# Qdrant при этом работает (снапшот создаётся на лету).
# Параметры: -Collections rag_chunks (по умолчанию — все коллекции), -Keep 7 (сколько наборов хранить),
#            -FullSnapshot (дополнительно полный снапшот всего хранилища Qdrant), -TimeoutSec 600.
param([string[]]$Collections = @(), [int]$Keep = 7, [switch]$FullSnapshot, [int]$TimeoutSec = 600)
. "$PSScriptRoot\_common.ps1"

Write-Title 'Qdrant: резервное копирование'
if (-not (Test-Http "$QdrantUrl/readyz")) { Write-Err 'Qdrant не отвечает — запустите 20-qdrant-start.ps1 (Docker Desktop должен работать)'; exit 1 }

$all = @((Get-Json "$QdrantUrl/collections").result.collections | ForEach-Object { $_.name })
$targets = @()
if ($Collections.Count -gt 0) {
    foreach ($c in $Collections) { if ($all -notcontains $c) { Write-Err "коллекция '$c' не найдена. Есть: $($all -join ', ')"; exit 1 } }
    $targets = $Collections
} else { $targets = $all }

if ($targets.Count -eq 0 -and -not $FullSnapshot) { Write-Info 'коллекций нет — бэкапить нечего'; exit 0 }

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$dest = Join-Path $QdrantBackups $stamp
New-Item -ItemType Directory -Force -Path $dest | Out-Null
$manifest = [ordered]@{
    timestamp = (Get-Date).ToString('o')
    qdrant    = (Get-Json "$QdrantUrl/").version
    collections = @()
    full_snapshot = $null
}

function Copy-WithHash([string]$Src, [string]$DstDir) {
    New-Item -ItemType Directory -Force -Path $DstDir | Out-Null
    $dst = Join-Path $DstDir (Split-Path $Src -Leaf)
    Copy-Item -Path $Src -Destination $dst -Force
    $f = Get-Item $dst
    return [ordered]@{ file = $f.Name; size_bytes = $f.Length; sha256 = (Get-FileHash $dst -Algorithm SHA256).Hash.ToLower() }
}

# --- Полный снапшот хранилища (опционально) ---
if ($FullSnapshot) {
    Write-Info 'создаю полный снапшот хранилища...'
    try {
        $snap = Post-Json "$QdrantUrl/snapshots" $null $TimeoutSec
        $name = $snap.result.name
        $src = Join-Path $QdrantSnapshots $name
        $deadline = (Get-Date).AddSeconds($TimeoutSec)
        while (-not (Test-Path $src) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
        if (-not (Test-Path $src)) { throw "файл снапшота не появился: $src" }
        $info = Copy-WithHash $src (Join-Path $dest 'full')
        Write-Ok "полный снапшот: $($info.file) ($([math]::Round($info.size_bytes/1MB,2)) МБ)"
        $manifest.full_snapshot = $info
    } catch { Write-Err "полный снапшот не удался: $($_.Exception.Message)" }
}

# --- Снапшоты коллекций ---
foreach ($c in $targets) {
    try {
        $snap = Post-Json "$QdrantUrl/collections/$c/snapshots" $null $TimeoutSec
        $name = $snap.result.name
        $src = Join-Path (Join-Path $QdrantSnapshots $c) $name
        $deadline = (Get-Date).AddSeconds($TimeoutSec)
        while (-not (Test-Path $src) -and (Get-Date) -lt $deadline) { Start-Sleep -Milliseconds 500 }
        if (-not (Test-Path $src)) { throw "файл снапшота не появился: $src" }
        $info = Copy-WithHash $src (Join-Path $dest $c)
        $points = $null
        try { $points = (Get-Json "$QdrantUrl/collections/$c").result.points_count } catch {}
        $manifest.collections += [ordered]@{ name = $c; points_count = $points; file = $info.file; size_bytes = $info.size_bytes; sha256 = $info.sha256 }
        Write-Ok ("{0}: {1} ({2:N2} МБ, точек {3})" -f $c, $info.file, ($info.size_bytes / 1MB), $points)
    } catch {
        Write-Err "${c}: $($_.Exception.Message)"
    }
}

$manifestPath = Join-Path $dest 'manifest.json'
$manifest | ConvertTo-Json -Depth 6 | Set-Content -Path $manifestPath -Encoding UTF8
Write-Info "манифест: $manifestPath"

# --- Ротация старых наборов ---
$sets = @(Get-ChildItem $QdrantBackups -Directory | Where-Object Name -match '^\d{8}-\d{6}$' | Sort-Object Name -Descending)
if ($Keep -gt 0 -and $sets.Count -gt $Keep) {
    $sets | Select-Object -Skip $Keep | ForEach-Object {
        Remove-Item $_.FullName -Recurse -Force -ErrorAction SilentlyContinue
        Write-Info "удалён старый бэкап: $($_.Name)"
    }
}
Write-Ok "бэкап готов: $dest (храним последних наборов: $Keep)"

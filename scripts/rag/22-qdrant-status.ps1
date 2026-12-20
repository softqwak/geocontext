# 22-qdrant-status.ps1 — состояние Qdrant: контейнер, версия, коллекции, размер данных, последние бэкапы.
. "$PSScriptRoot\_common.ps1"
$ErrorActionPreference = 'Continue'   # нативные команды (ollama/docker/curl) пишут прогресс в stderr — не считаем это ошибкой

Write-Title 'Контейнер qdrant'
$docker = Get-DockerCmd
if ($docker -and (Test-DockerRunning)) {
    & $docker ps -a --filter 'name=^/qdrant$' --format 'table {{.Names}}\t{{.Status}}\t{{.Ports}}'
    if ((& $docker ps -a --filter 'name=^/qdrant$' --format '{{.Names}}') -notcontains 'qdrant') { Write-Warn 'контейнер ещё не создан — запустите 20-qdrant-start.ps1' }
} else { Write-Warn 'Docker не запущен — статус контейнера недоступен' }

if (Test-Http "$QdrantUrl/readyz") {
    $root = Get-Json "$QdrantUrl/"
    Write-Ok "API доступен: $QdrantUrl (Qdrant $($root.version))"
    Write-Title 'Коллекции'
    $cols = (Get-Json "$QdrantUrl/collections").result.collections
    if (-not $cols -or $cols.Count -eq 0) { Write-Info 'коллекций нет (создать: 26-qdrant-init-collection.ps1)' }
    foreach ($c in $cols) {
        try {
            $info = (Get-Json "$QdrantUrl/collections/$($c.name)").result
            $dense = $info.config.params.vectors.dense
            $sparse = $info.config.params.sparse_vectors
            $vec = if ($dense) { "dense $($dense.size)/$($dense.distance)" } else { 'dense: по умолчанию' }
            if ($sparse) { $vec += ", sparse: $((@($sparse.PSObject.Properties.Name)) -join ',')" }
            Write-Ok ("{0}: точек {1}, статус {2}, {3}" -f $c.name, $info.points_count, $info.status, $vec)
        } catch { Write-Warn "$($c.name): не удалось получить информацию" }
    }
    Write-Title 'Размер данных в контейнере'
    if ($docker) { & $docker exec qdrant du -sh /qdrant/storage /qdrant/snapshots 2>$null }
} else {
    Write-Warn 'Qdrant API не отвечает (127.0.0.1:6333). Запуск: 20-qdrant-start.ps1'
}

Write-Title 'Локальные папки'
$snapCount = @(Get-ChildItem $QdrantSnapshots -Recurse -File -ErrorAction SilentlyContinue).Count
$snapSize = (Get-ChildItem $QdrantSnapshots -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum
Write-Info ("снапшоты: {0} файлов, {1:N1} МБ  ({2})" -f $snapCount, ($snapSize / 1MB), $QdrantSnapshots)
$bk = @(Get-ChildItem $QdrantBackups -Directory -ErrorAction SilentlyContinue | Where-Object Name -match '^\d{8}-\d{6}$' | Sort-Object Name -Descending)
if ($bk.Count -eq 0) { Write-Info "бэкапов пока нет ($QdrantBackups)" }
else {
    Write-Info ("бэкапов: {0}, последний: {1}" -f $bk.Count, $bk[0].Name)
    $bk | Select-Object -First 3 | ForEach-Object {
        $size = (Get-ChildItem $_.FullName -Recurse -File | Measure-Object Length -Sum).Sum
        Write-Info ("  {0}  {1:N1} МБ" -f $_.Name, ($size / 1MB))
    }
}
$logFiles = @(Get-ChildItem $QdrantLogs -File -ErrorAction SilentlyContinue)
Write-Info ("сохранённых логов: {0}  ({1})" -f $logFiles.Count, $QdrantLogs)

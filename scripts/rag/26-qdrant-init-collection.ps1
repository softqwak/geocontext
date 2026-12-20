# 26-qdrant-init-collection.ps1 — создать коллекцию Qdrant для гибридного поиска (вариант B) и индексы payload.
# Коллекция rag_chunks: именованный плотный вектор "dense" (1024, Cosine — под bge-m3)
# и разреженный вектор "sparse" (BM25/bge-m3 lexical — заполняет клиент при индексации).
# Если коллекция уже есть — ничего не меняет и показывает её параметры. -Recreate — удалить и создать заново (ОПАСНО: данные пропадут).
# -SkipIndexes — не создавать индексы payload-полей.
# Схема payload: source, doc_id, section, lang, content_hash (keyword), page (integer).
param([string]$Name = 'rag_chunks', [int]$DenseSize = 1024, [string]$Distance = 'Cosine', [switch]$Recreate, [switch]$SkipIndexes)
. "$PSScriptRoot\_common.ps1"

Write-Title "Qdrant: коллекция '$Name'"
if (-not (Test-Http "$QdrantUrl/readyz")) { Write-Err 'Qdrant не отвечает — запустите 20-qdrant-start.ps1'; exit 1 }

$info = $null
try { $info = (Get-Json "$QdrantUrl/collections/$Name").result } catch {}
if ($info) {
    if (-not $Recreate) {
        Write-Ok "коллекция уже существует: точек $($info.points_count), статус $($info.status)"
        $d = $info.config.params.vectors.dense
        if ($d) { Write-Info "dense: size=$($d.size), distance=$($d.distance)" }
        $sp = $info.config.params.sparse_vectors
        if ($sp) { Write-Info ("sparse: " + (@($sp.PSObject.Properties.Name) -join ', ')) }
        $ps = $info.payload_schema
        if ($ps) {
            Write-Info 'индексы payload:'
            $ps.PSObject.Properties | ForEach-Object { Write-Info ("  {0} ({1})" -f $_.Name, $_.Value.data_type) }
        }
        Write-Info 'Чтобы пересоздать коллекцию с нуля, запустите с -Recreate (все данные коллекции будут удалены).'
        exit 0
    }
    Write-Warn "удаляю существующую коллекцию '$Name' (-Recreate)..."
    Invoke-RestMethod -Uri "$QdrantUrl/collections/$Name" -Method Delete -TimeoutSec 60 -UseBasicParsing | Out-Null
    Start-Sleep -Seconds 1
}

$body = @{
    vectors          = @{ dense = @{ size = $DenseSize; distance = $Distance; on_disk = $false } }
    sparse_vectors   = @{ sparse = @{ index = @{ on_disk = $false } } }
    shard_number     = 1
    replication_factor = 1
}
try {
    $res = Post-Json "$QdrantUrl/collections/$Name" $body 60 'Put'
    if ($res.status -eq 'ok') { Write-Ok "коллекция '$Name' создана (dense $DenseSize/$Distance + sparse)" } else { Write-Warn "ответ Qdrant: $($res | ConvertTo-Json -Compress -Depth 4)" }
} catch {
    Write-Err "не удалось создать коллекцию: $($_.Exception.Message)"
    exit 1
}

if (-not $SkipIndexes) {
    $indexes = @(
        @{ field_name = 'source';       field_schema = 'keyword' },
        @{ field_name = 'doc_id';       field_schema = 'keyword' },
        @{ field_name = 'section';      field_schema = 'keyword' },
        @{ field_name = 'lang';         field_schema = 'keyword' },
        @{ field_name = 'content_hash'; field_schema = 'keyword' },
        @{ field_name = 'page';         field_schema = 'integer' }
    )
    foreach ($ix in $indexes) {
        try {
            $r = Post-Json "$QdrantUrl/collections/$Name/index?wait=true" $ix 60 'Put'
            Write-Ok "индекс payload: $($ix.field_name) ($($ix.field_schema)) -> $($r.result.status)"
        } catch { Write-Warn "индекс $($ix.field_name) не создан: $($_.Exception.Message)" }
    }
}
Write-Info 'Готово. Проверка: 22-qdrant-status.ps1'

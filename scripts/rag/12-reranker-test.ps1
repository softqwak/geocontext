# 12-reranker-test.ps1 — проверить реранкер: отправить запрос и показать, как он упорядочил документы.
# Запускать после 10-reranker-start.ps1.
# Параметры: -TopN 3 (сколько результатов вернуть), -Port 8081.
param([int]$Port = 8081, [int]$TopN = 3)
. "$PSScriptRoot\_common.ps1"

$url = "http://127.0.0.1:$Port"
if (-not (Test-Http "$url/health")) { Write-Err "реранкер не запущен ($url) — сначала 10-reranker-start.ps1"; exit 1 }

$query = 'Как работает гибридный поиск в Qdrant и зачем нужен реранкер?'
$docs = @(
    'Реранкер получает вопрос и найденные фрагменты, оценивает каждый по степени релевантности и оставляет лучшие для языковой модели.',
    'Qdrant хранит векторы и поддерживает гибридный поиск: плотные векторы bge-m3 складываются с разреженными BM25 через Reciprocal Rank Fusion.',
    'Рецепт борща: свёкла, капуста, картофель, морковь, лук и томатная паста, варить 40 минут на медленном огне.',
    'Ollama запускает локальные модели на видеокарте; контекст задаётся параметром num_ctx при генерации.'
)

Write-Title "Запрос к реранкеру: $url/rerank"
$body = @{ model = 'bge-reranker-v2-m3'; query = $query; documents = $docs; top_n = $TopN }
try {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $r = Post-Json "$url/rerank" $body 60
    $sw.Stop()
} catch {
    Write-Err "запрос не удался: $($_.Exception.Message)"
    exit 1
}

Write-Info ("Вопрос: " + $query)
Write-Info ("Время: {0:N2} с" -f $sw.Elapsed.TotalSeconds)
Write-Ok 'Результаты (чем выше score, тем релевантнее):'
$r.results | ForEach-Object {
    Write-Host ("  score={0:N4}  doc[{1}]  {2}..." -f $_.relevance_score, $_.index, $docs[$_.index].Substring(0, [Math]::Min(90, $docs[$_.index].Length)))
}

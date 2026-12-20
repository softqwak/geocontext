# 30-host-relay.ps1 — host-relay для доступа контейнера rag к нативным Ollama (127.0.0.1:11434)
# и реранкеру (127.0.0.1:8081). Слушает только адрес Docker-шлюза (по умолчанию host.docker.internal
# со стороны контейнера), проксирует два фиксированных пути и не открывает Ollama локальной сети.
# Требует прав администратора для правила брандмауэра только для подсети Docker.
# Параметры: -BindAddress (по умолчанию определяется из docker network inspect cybercore-rag-net),
#             -OllamaPort 11434, -RerankerPort 8081, -Remove (удалить правило брандмауэра).
param(
    [string]$BindAddress = '',
    [int]$OllamaPort = 11434,
    [int]$RerankerPort = 8081,
    [switch]$Remove
)
. "$PSScriptRoot\_common.ps1"

$ruleName = 'GeoContext RAG host relay'
if ($Remove) {
    Remove-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue
    Write-Ok "правило брандмауэра '$ruleName' удалено"
    exit 0
}

if (-not $BindAddress) {
    $docker = Get-DockerCmd
    if ($docker) {
        try {
            $gateway = (& $docker network inspect cybercore-rag-net --format '{{(index .IPAM.Config 0).Gateway}}' 2>$null).Trim()
            if ($gateway) { $BindAddress = $gateway }
        } catch {}
    }
}
if (-not $BindAddress) { $BindAddress = '0.0.0.0' }
Write-Warn "relay слушает $BindAddress и проксирует только /api/embed, /api/chat, /api/tags на 127.0.0.1:$OllamaPort и /rerank, /health на 127.0.0.1:$RerankerPort"
Write-Warn 'Запуск требует прав администратора для HttpListener и правила брандмауэра. Сетевой путь проверьте из контейнера rag.'

# Правило брандмауэра только для подсети Docker (частный профиль).
$subnet = if ($BindAddress -match '^\d+\.\d+\.\d+\.\d+$') {
    ($BindAddress -replace '\.\d+$', '.0') + '/16'
} else { '172.16.0.0/12' }
Remove-NetFirewallRule -DisplayName $ruleName -ErrorAction SilentlyContinue
New-NetFirewallRule -DisplayName $ruleName -Direction Inbound -Protocol TCP -LocalPort $OllamaPort,$RerankerPort `
    -RemoteAddress $subnet -Action Allow -Profile Private | Out-Null

# Простой HTTP-релей на HttpListener: фиксированный allowlist путей, без пересылки заголовков авторизации.
$listenerOllama = [System.Net.HttpListener]::new()
$listenerOllama.Prefixes.Add("http://${BindAddress}:${OllamaPort}/")
$listenerReranker = [System.Net.HttpListener]::new()
$listenerReranker.Prefixes.Add("http://${BindAddress}:${RerankerPort}/")
$listenerOllama.Start(); $listenerReranker.Start()
$client = [System.Net.Http.HttpClient]::new()
try {
    while ($true) {
        $task = [System.Threading.Tasks.Task]::WhenAny($listenerOllama.GetContextAsync(), $listenerReranker.GetContextAsync())
        $task.Wait()
        # WaitAny возвращает завершившийся Task<HttpListenerContext>; определяем по порту запроса.
        $context = $task.Result.GetAwaiter().GetResult()
        $localPort = $context.Request.Url.Port
        $path = $context.Request.Url.AbsolutePath
        $allowed = if ($localPort -eq $OllamaPort) { @('/api/embed','/api/chat','/api/tags') -contains $path }
                   elseif ($localPort -eq $RerankerPort) { @('/rerank','/v1/rerank','/health') -contains $path }
                   else { $false }
        if (-not $allowed) { $context.Response.StatusCode = 404; $context.Response.Close(); continue }
        $targetPort = if ($localPort -eq $OllamaPort) { $OllamaPort } else { $RerankerPort }
        $method = [System.Net.Http.HttpMethod]::new($context.Request.HttpMethod)
        $request = [System.Net.Http.HttpRequestMessage]::new($method, "http://127.0.0.1:${targetPort}${path}")
        $memory = [System.IO.MemoryStream]::new()
        $context.Request.InputStream.CopyTo($memory)
        $request.Content = [System.Net.Http.ByteArrayContent]::new($memory.ToArray())
        if ($context.Request.ContentType) { $request.Content.Headers.TryAddWithoutValidation('Content-Type', $context.Request.ContentType) }
        try {
            $response = $client.Send($request, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead)
            $context.Response.StatusCode = [int]$response.StatusCode
            foreach ($header in $response.Headers) { foreach ($value in $header.Value) { $context.Response.Headers[$header.Key] = ($value -join ', ') } }
            $stream = $response.Content.ReadAsStream()
            $stream.CopyTo($context.Response.OutputStream)
            $stream.Dispose(); $response.Dispose()
        } catch {
            $context.Response.StatusCode = 502
        }
        $context.Response.Close()
    }
} finally {
    $listenerOllama.Stop(); $listenerReranker.Stop(); $client.Dispose()
}

using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace GeoContext;

/// <summary>Публичные данные агента, полученные с его HTTPS-origin.</summary>
/// <param name="Did">DID агента формата did:cybercore:...</param>
/// <param name="Name">Необязательное отображаемое имя из кибервизитки или списка агента.</param>
/// <param name="LegacyV1">Агент поддерживает только совместимый вход VIEWER-ASSERTION/1.</param>
/// <param name="Avatar">Безопасный data URL аватара из кибервизитки или null.</param>
internal sealed record DiscoveredAgent(string Did, string? Name, bool LegacyV1 = false, string? Avatar = null);

/// <summary>Автоматическое получение DID агента по его HTTPS-origin.</summary>
internal interface IAgentDiscovery
{
    /// <summary>Возвращает DID агента или null, если агент недоступен либо ответ некорректен.</summary>
    /// <param name="origin">Канонический HTTPS-origin агента без пути и параметров.</param>
    /// <param name="cancellationToken">Токен отмены запроса.</param>
    Task<DiscoveredAgent?> DiscoverAsync(string origin, CancellationToken cancellationToken = default);
}

/// <summary>
/// Получает DID агента из его публичной кибервизитки <c>/api/agents/cybercard</c>,
/// а при её отсутствии — из публичного списка <c>/api/agents</c>. Запрос выполняется
/// только по HTTPS, без редиректов и только на публичные сетевые адреса, чтобы
/// подтверждение агента нельзя было использовать для доступа к внутренней сети узла.
/// </summary>
internal sealed class AgentDiscovery : IAgentDiscovery
{
    private const int MaxCardBytes = 1024 * 1024;
    private const int MaxListBytes = 64 * 1024;
    private const int MaxAvatarChars = 512 * 1024;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(5);
    private static readonly Lazy<AgentDiscovery> Shared = new(() => new AgentDiscovery());

    private readonly HttpClient client;

    /// <summary>Общий экземпляр для рабочего приложения.</summary>
    internal static AgentDiscovery Default => Shared.Value;

    /// <summary>Создаёт клиент обнаружения с защищённым сетевым обработчиком.</summary>
    public AgentDiscovery() : this(CreateHandler()) { }

    /// <summary>Создаёт клиент обнаружения с заданным обработчиком (для тестов).</summary>
    /// <param name="handler">HTTP-обработчик запросов.</param>
    internal AgentDiscovery(HttpMessageHandler handler)
    {
        client = new HttpClient(handler, disposeHandler: true)
        {
            Timeout = RequestTimeout
        };
    }

    /// <inheritdoc />
    public async Task<DiscoveredAgent?> DiscoverAsync(string origin, CancellationToken cancellationToken = default)
    {
        if (!Viewer.TryAgentOrigin(origin, out var canonical) ||
            !Uri.TryCreate(canonical, UriKind.Absolute, out var baseUri))
            return null;

        DiscoveredAgent? found = null;
        using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            timeout.CancelAfter(TotalTimeout);
            try
            {
                using (var card = await GetJsonAsync(new Uri(baseUri, "/api/agents/cybercard"), MaxCardBytes, timeout.Token))
                {
                    if (card is not null && TryReadCard(card.RootElement, out var agent))
                        found = agent;
                }
                if (found is null)
                {
                    using var list = await GetJsonAsync(new Uri(baseUri, "/api/agents"), MaxListBytes, timeout.Token);
                    if (list is not null && TryReadList(list.RootElement, canonical, out var agent))
                        found = agent;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }
        if (found is null) return null;
        return found with { LegacyV1 = await ProbeLegacyV1Async(baseUri, cancellationToken) };
    }

    /// <summary>
    /// Определяет, поддерживает ли агент публичный запуск /2. Старые агенты без этого маршрута
    /// отвечают 401/404; рабочий маршрут /2 на некорректный запрос отвечает 400.
    /// </summary>
    private async Task<bool> ProbeLegacyV1Async(Uri baseUri, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                new Uri(baseUri, "/api/viewer/v2/request?req="));
            request.Headers.UserAgent.ParseAdd("GeoContext-AgentDiscovery/1");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            return response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Собирает безопасное имя агента: из ответа агента либо из hostname.</summary>
    /// <param name="origin">Канонический HTTPS-origin агента.</param>
    /// <param name="suggested">Имя, предложенное агентом.</param>
    internal static string DefaultAgentName(string origin, string? suggested = null)
    {
        var clean = CleanName(suggested);
        if (clean is not null) return clean;
        var host = new Uri(origin).Host;
        return host.Length <= 200 ? host : host[..200];
    }

    private async Task<JsonDocument?> GetJsonAsync(Uri uri, int maxBytes, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.Accept.ParseAdd("application/json");
            request.Headers.UserAgent.ParseAdd("GeoContext-AgentDiscovery/1");
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode) return null;
            if (response.Content.Headers.ContentLength is long contentLength && contentLength > maxBytes) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > maxBytes) return null;
                buffer.Write(chunk, 0, read);
            }
            return JsonDocument.Parse(buffer.ToArray());
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool TryReadCard(JsonElement root, out DiscoveredAgent agent)
    {
        agent = default!;
        if (root.ValueKind != JsonValueKind.Object || !TryReadDid(root, out var did)) return false;
        var name = CleanName(ReadString(root, "principalName")) ?? CleanName(ReadString(root, "name"));
        agent = new DiscoveredAgent(did, name, Avatar: ReadAvatar(root));
        return true;
    }

    private static string? ReadAvatar(JsonElement root)
    {
        string?[] candidates =
        [
            ReadNested(root, "humanLayer", "avatarFull"),
            ReadNested(root, "humanLayer", "avatarThumb"),
            ReadNested(root, "properties", "avatarFull"),
            ReadNested(root, "properties", "avatarThumb")
        ];
        foreach (var candidate in candidates)
        {
            var avatar = CleanAvatar(candidate);
            if (avatar is not null) return avatar;
        }
        return null;
    }

    private static string? ReadNested(JsonElement root, string container, string name) =>
        TryGet(root, container, out var value) && value.ValueKind == JsonValueKind.Object
            ? ReadString(value, name)
            : null;

    private static string? CleanAvatar(string? value)
    {
        var avatar = value?.Trim() ?? string.Empty;
        if (avatar.Length == 0 || avatar.Length > MaxAvatarChars) return null;
        const string prefix = "data:image/";
        const string suffix = ";base64";
        if (!avatar.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        var comma = avatar.IndexOf(',');
        if (comma < prefix.Length + suffix.Length || !avatar[..comma].EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            return null;
        var media = avatar[prefix.Length..(comma - suffix.Length)].ToLowerInvariant();
        if (media is not ("png" or "jpeg" or "jpg" or "webp" or "gif" or "avif")) return null;
        var payload = avatar[(comma + 1)..];
        if (payload.Length == 0 || payload.Length % 4 == 1) return null;
        var padding = payload.EndsWith("==", StringComparison.Ordinal) ? 2
            : payload.EndsWith('=') ? 1 : 0;
        if (payload.Length == padding) return null;
        if (padding > 0 && payload.Length % 4 != 0) return null;
        for (var index = 0; index < payload.Length - padding; index++)
        {
            var symbol = payload[index];
            if (symbol is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '+' or '/')
                continue;
            return null;
        }
        return "data:image/" + media + ";base64," + payload;
    }

    private static bool TryReadList(JsonElement root, string origin, out DiscoveredAgent agent)
    {
        agent = default!;
        if (root.ValueKind != JsonValueKind.Object ||
            !TryGet(root, "items", out var items) || items.ValueKind != JsonValueKind.Array)
            return false;
        var candidates = new List<(DiscoveredAgent Agent, string? Url)>();
        foreach (var item in items.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !TryReadDid(item, out var did)) continue;
            var name = CleanName(ReadString(item, "name")) ?? CleanName(ReadString(item, "principalName"));
            var url = ReadString(item, "publicUrl") ?? ReadString(item, "agentUrl");
            candidates.Add((new DiscoveredAgent(did, name), url));
        }
        if (candidates.Count == 0) return false;
        foreach (var candidate in candidates)
        {
            if (candidate.Url is not null && Viewer.TryAgentOrigin(candidate.Url, out var candidateOrigin) &&
                string.Equals(candidateOrigin, origin, StringComparison.OrdinalIgnoreCase))
            {
                agent = candidate.Agent;
                return true;
            }
        }
        if (candidates.Count != 1) return false;
        agent = candidates[0].Agent;
        return true;
    }

    private static bool TryReadDid(JsonElement root, out string did)
    {
        did = string.Empty;
        var value = ReadString(root, "did")?.Trim() ?? string.Empty;
        if (value.Length is 0 or > 200) return false;
        using var key = Viewer.TryImportDid(value);
        if (key is null) return false;
        did = value;
        return true;
    }

    private static string? ReadString(JsonElement root, string name)
        => TryGet(root, name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool TryGet(JsonElement root, string name, out JsonElement value)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    private static string? CleanName(string? value)
    {
        var name = value?.Trim() ?? string.Empty;
        if (name.Length == 0 || name.Length > 200 || name.Any(char.IsControl)) return null;
        return name;
    }

    private static SocketsHttpHandler CreateHandler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = RequestTimeout,
        PooledConnectionLifetime = TimeSpan.FromMinutes(1),
        ConnectCallback = async (context, cancellationToken) =>
        {
            var host = context.DnsEndPoint.Host;
            IPAddress[] addresses;
            if (IPAddress.TryParse(host, out var literal))
                addresses = [literal];
            else
                addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
            foreach (var address in addresses)
            {
                if (!IsPublicAddress(address)) continue;
                var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
                {
                    NoDelay = true
                };
                try
                {
                    await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch (Exception ex) when (ex is SocketException or OperationCanceledException)
                {
                    socket.Dispose();
                    if (ex is OperationCanceledException) throw;
                }
            }
            throw new HttpRequestException("Агент недоступен по публичному HTTPS-адресу.");
        }
    };

    /// <summary>Проверяет, что адрес является публичным unicast-адресом, а не локальным и не служебным.</summary>
    internal static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return false;
        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            if (bytes[0] is 0 or 10 or 127 || bytes[0] >= 224) return false;
            if (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127) return false;
            if (bytes[0] == 169 && bytes[1] == 254) return false;
            if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return false;
            if (bytes[0] == 192 && bytes[1] == 168) return false;
            if (bytes[0] == 192 && bytes[1] == 0 && bytes[2] is 0 or 2) return false;
            if (bytes[0] == 198 && bytes[1] is 18 or 19) return false;
            if (bytes[0] == 198 && bytes[1] == 51 && bytes[2] == 100) return false;
            if (bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113) return false;
            return true;
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // Глобальный unicast 2000::/3; документационный 2001:db8::/32 не является публичным агентом.
            if ((bytes[0] & 0xe0) != 0x20) return false;
            if (bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8) return false;
            return true;
        }
        return false;
    }
}

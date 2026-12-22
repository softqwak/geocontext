using System.Text.Json;

namespace GeoContext;

/// <summary>Агент, которому разрешён вход в публичный кабинет.</summary>
/// <param name="Name">Отображаемое имя.</param>
/// <param name="Url">HTTPS-origin агента.</param>
/// <param name="Did">Подтверждённый DID агента.</param>
/// <param name="Source">Источник записи: config или cabinet.</param>
/// <param name="AddedAt">Время добавления через кабинет.</param>
public sealed record TrustedAgentInfo(string Name, string Url, string Did, string Source, DateTimeOffset? AddedAt);

/// <summary>Запрос неизвестного агента на подключение к узлу.</summary>
/// <param name="Url">HTTPS-origin агента.</param>
/// <param name="Attempts">Сколько раз агент пытался войти.</param>
/// <param name="FirstSeenAt">Первая попытка.</param>
/// <param name="LastSeenAt">Последняя попытка.</param>
public sealed record AgentRequestInfo(string Url, int Attempts, DateTimeOffset FirstSeenAt, DateTimeOffset LastSeenAt);

/// <summary>
/// Реестр подтверждённых агентов публичного кабинета: записи из конфигурации PublicAgents
/// и добавленные владельцем через кабинет. Хранится в томе данных узла, чтобы переживать
/// перезапуск и попадать в резервную копию.
/// </summary>
internal sealed class PublicAgentDirectory
{
    private const int MaxDynamicAgents = 16;
    private const int MaxRequests = 20;
    private static readonly TimeSpan RequestTtl = TimeSpan.FromDays(14);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly object gate = new();
    private readonly Deployment deployment;
    private readonly string path;
    private readonly List<StoredAgent> dynamicAgents;
    private readonly List<StoredRequest> requests;

    /// <summary>Создаёт реестр и загружает сохранённые записи.</summary>
    public PublicAgentDirectory(Deployment deployment, StoragePaths storage)
    {
        this.deployment = deployment;
        path = Path.Combine(storage.Data, "public-agents.json");
        var stored = Load();
        dynamicAgents = stored?.Agents?.Where(IsValidStored).ToList() ?? [];
        requests = stored?.Requests?
            .Where(item => Viewer.TryAgentOrigin(item.Url, out _)).ToList() ?? [];
        PruneRequests(DateTimeOffset.UtcNow);
    }

    /// <summary>Все подтверждённые агенты: конфигурация и добавленные через кабинет.</summary>
    public IReadOnlyList<TrustedAgentInfo> List()
    {
        lock (gate)
        {
            var result = new List<TrustedAgentInfo>(deployment.Agents.Count + dynamicAgents.Count);
            foreach (var agent in deployment.Agents)
                result.Add(new TrustedAgentInfo(agent.Name, agent.Url, agent.Did, "config", null));
            foreach (var agent in dynamicAgents)
                result.Add(new TrustedAgentInfo(agent.Name!, agent.Url!, agent.Did!, "cabinet", agent.AddedAt));
            return result;
        }
    }

    /// <summary>Агенты для экрана входа без раскрытия DID.</summary>
    public IReadOnlyList<AgentHint> LoginAgents()
    {
        lock (gate)
        {
            var result = new List<AgentHint>(deployment.Agents.Count + dynamicAgents.Count);
            foreach (var agent in deployment.Agents)
                result.Add(new AgentHint(agent.Name, agent.Url, string.Empty));
            foreach (var agent in dynamicAgents)
                result.Add(new AgentHint(agent.Name!, agent.Url!, string.Empty));
            return result;
        }
    }

    /// <summary>Ищет подтверждённого агента по каноническому HTTPS-origin.</summary>
    public bool TryResolve(string origin, out AgentHint agent)
    {
        lock (gate)
        {
            foreach (var item in deployment.Agents)
            {
                if (string.Equals(item.Url, origin, StringComparison.OrdinalIgnoreCase))
                {
                    agent = item;
                    return true;
                }
            }
            foreach (var item in dynamicAgents)
            {
                if (string.Equals(item.Url, origin, StringComparison.OrdinalIgnoreCase))
                {
                    agent = new AgentHint(item.Name!, item.Url!, item.Did!);
                    return true;
                }
            }
        }
        agent = default!;
        return false;
    }

    /// <summary>Проверяет, что DID входит в список подтверждённых владельцев.</summary>
    public bool IsOwnerDid(string did)
    {
        if (!deployment.ViewerV2) return false;
        lock (gate)
        {
            return deployment.Agents.Any(a => string.Equals(a.Did, did, StringComparison.Ordinal))
                || dynamicAgents.Any(a => string.Equals(a.Did, did, StringComparison.Ordinal));
        }
    }

    /// <summary>Регистрирует запрос неизвестного агента для уведомления владельца.</summary>
    /// <returns>Истина, если запрос появился впервые.</returns>
    public bool RecordRequest(string origin)
    {
        lock (gate)
        {
            foreach (var item in deployment.Agents)
                if (string.Equals(item.Url, origin, StringComparison.OrdinalIgnoreCase)) return false;
            foreach (var item in dynamicAgents)
                if (string.Equals(item.Url, origin, StringComparison.OrdinalIgnoreCase)) return false;

            var now = DateTimeOffset.UtcNow;
            PruneRequests(now);
            var existing = requests.FirstOrDefault(r =>
                string.Equals(r.Url, origin, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                existing.Attempts++;
                existing.LastSeenAt = now;
                Save();
                return false;
            }
            if (requests.Count >= MaxRequests)
                requests.RemoveAt(0);
            requests.Add(new StoredRequest
            {
                Url = origin,
                Attempts = 1,
                FirstSeenAt = now,
                LastSeenAt = now
            });
            Save();
            return true;
        }
    }

    /// <summary>Необработанные запросы агентов для уведомления в кабинете.</summary>
    public IReadOnlyList<AgentRequestInfo> Requests()
    {
        lock (gate)
        {
            PruneRequests(DateTimeOffset.UtcNow);
            return requests
                .Select(r => new AgentRequestInfo(r.Url!, r.Attempts, r.FirstSeenAt, r.LastSeenAt))
                .ToArray();
        }
    }

    /// <summary>Добавляет доверенного агента через кабинет.</summary>
    public (TrustedAgentInfo? Agent, string? Error) AddAgent(string? name, string? url, string? did)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        var cleanDid = did?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName) || cleanName.Length > 200 ||
            cleanName.Any(char.IsControl))
            return (null, "invalid_name");
        if (!Viewer.TryAgentOrigin(url?.Trim(), out var origin))
            return (null, "invalid_agent");
        using var key = Viewer.TryImportDid(cleanDid);
        if (key is null)
            return (null, "invalid_did");

        lock (gate)
        {
            if (!deployment.ViewerV2)
                return (null, "not_public");
            if (deployment.Agents.Any(a => string.Equals(a.Url, origin, StringComparison.OrdinalIgnoreCase)) ||
                dynamicAgents.Any(a => string.Equals(a.Url, origin, StringComparison.OrdinalIgnoreCase)))
                return (null, "agent_exists");
            if (deployment.Agents.Any(a => string.Equals(a.Did, cleanDid, StringComparison.Ordinal)) ||
                dynamicAgents.Any(a => string.Equals(a.Did, cleanDid, StringComparison.Ordinal)))
                return (null, "did_exists");
            if (dynamicAgents.Count >= MaxDynamicAgents)
                return (null, "limit_reached");

            var added = new StoredAgent
            {
                Name = cleanName,
                Url = origin,
                Did = cleanDid,
                AddedAt = DateTimeOffset.UtcNow
            };
            dynamicAgents.Add(added);
            requests.RemoveAll(r => string.Equals(r.Url, origin, StringComparison.OrdinalIgnoreCase));
            Save();
            return (new TrustedAgentInfo(added.Name!, added.Url!, added.Did!, "cabinet", added.AddedAt), null);
        }
    }

    /// <summary>Удаляет агента, добавленного через кабинет. Агенты из конфигурации не удаляются.</summary>
    public bool RemoveAgent(string? url)
    {
        if (!Viewer.TryAgentOrigin(url?.Trim(), out var origin)) return false;
        lock (gate)
        {
            var index = dynamicAgents.FindIndex(a =>
                string.Equals(a.Url, origin, StringComparison.OrdinalIgnoreCase));
            if (index < 0) return false;
            dynamicAgents.RemoveAt(index);
            Save();
            return true;
        }
    }

    /// <summary>Скрывает запрос агента без добавления в доверенные.</summary>
    public bool DismissRequest(string? url)
    {
        if (!Viewer.TryAgentOrigin(url?.Trim(), out var origin)) return false;
        lock (gate)
        {
            var removed = requests.RemoveAll(r =>
                string.Equals(r.Url, origin, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed) Save();
            return removed;
        }
    }

    private void PruneRequests(DateTimeOffset now)
    {
        var cutoff = now - RequestTtl;
        requests.RemoveAll(r => r.LastSeenAt < cutoff);
    }

    private StoredFile? Load()
    {
        try
        {
            if (!File.Exists(path)) return null;
            return JsonSerializer.Deserialize<StoredFile>(File.ReadAllText(path), Json);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temp = path + ".tmp";
            var data = new StoredFile { Agents = dynamicAgents, Requests = requests };
            File.WriteAllText(temp, JsonSerializer.Serialize(data, Json));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ошибка записи не должна ронять текущий запрос; изменение остаётся в памяти до перезапуска.
        }
    }

    private static bool IsValidStored(StoredAgent item)
    {
        if (string.IsNullOrWhiteSpace(item.Name) || item.Name.Length > 200 ||
            item.Name.Any(char.IsControl) || !Viewer.TryAgentOrigin(item.Url, out _) ||
            string.IsNullOrWhiteSpace(item.Did)) return false;
        using var key = Viewer.TryImportDid(item.Did);
        return key is not null;
    }

    private sealed class StoredFile
    {
        public List<StoredAgent>? Agents { get; set; }
        public List<StoredRequest>? Requests { get; set; }
    }

    private sealed class StoredAgent
    {
        public string? Name { get; set; }
        public string? Url { get; set; }
        public string? Did { get; set; }
        public DateTimeOffset AddedAt { get; set; }
    }

    private sealed class StoredRequest
    {
        public string? Url { get; set; }
        public int Attempts { get; set; }
        public DateTimeOffset FirstSeenAt { get; set; }
        public DateTimeOffset LastSeenAt { get; set; }
    }
}

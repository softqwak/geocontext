using System.Text.Json;

namespace GeoContext;

/// <summary>Агент, которому разрешён вход в публичный кабинет.</summary>
/// <param name="Name">Отображаемое имя.</param>
/// <param name="Url">HTTPS-origin агента.</param>
/// <param name="Did">Подтверждённый DID агента.</param>
/// <param name="Source">Источник записи: config или cabinet.</param>
/// <param name="AddedAt">Время добавления через кабинет.</param>
/// <param name="LegacyV1">Агент использует совместимый вход VIEWER-ASSERTION/1.</param>
public sealed record TrustedAgentInfo(string Name, string Url, string Did, string Source, DateTimeOffset? AddedAt,
    bool LegacyV1 = false);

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
    private readonly Func<string, string, bool>? replaceFile;
    private readonly List<StoredAgent> dynamicAgents;
    private readonly List<StoredRequest> requests;
    private bool autoTrust;

    /// <summary>Создаёт реестр и загружает сохранённые записи.</summary>
    /// <param name="deployment">Параметры развёртывания.</param>
    /// <param name="storage">Каталоги данных узла.</param>
    /// <param name="replaceFile">Необязательная проверяемая замена файла реестра для тестов.</param>
    public PublicAgentDirectory(Deployment deployment, StoragePaths storage, Func<string, string, bool>? replaceFile = null)
    {
        this.deployment = deployment;
        this.replaceFile = replaceFile;
        path = Path.Combine(storage.Data, "public-agents.json");
        var stored = Load();
        dynamicAgents = stored?.Agents?.Where(IsValidStored).ToList() ?? [];
        requests = stored?.Requests?
            .Where(item => Viewer.TryAgentOrigin(item.Url, out _)).ToList() ?? [];
        autoTrust = stored?.AutoTrust ?? false;
        PruneRequests(DateTimeOffset.UtcNow);
    }

    /// <summary>Доверяет ли узел новым агентам автоматически при попытке входа.</summary>
    public bool AutoTrust
    {
        get
        {
            lock (gate) return autoTrust;
        }
    }

    /// <summary>Включает или выключает автоматическое доверие новым агентам.</summary>
    /// <param name="enabled">Новое значение настройки.</param>
    /// <returns>Истина, если настройка сохранена в файле реестра.</returns>
    public bool SetAutoTrust(bool enabled)
    {
        lock (gate)
        {
            if (autoTrust == enabled) return true;
            if (!TrySave(dynamicAgents, requests, enabled)) return false;
            autoTrust = enabled;
            return true;
        }
    }

    /// <summary>Все подтверждённые агенты: конфигурация и добавленные через кабинет.</summary>
    public IReadOnlyList<TrustedAgentInfo> List()
    {
        lock (gate)
        {
            var result = new List<TrustedAgentInfo>(deployment.Agents.Count + dynamicAgents.Count);
            foreach (var agent in deployment.Agents)
                result.Add(new TrustedAgentInfo(agent.Name, agent.Url, agent.Did, "config", null, agent.LegacyV1));
            foreach (var agent in dynamicAgents)
                result.Add(new TrustedAgentInfo(agent.Name!, agent.Url!, agent.Did!, "cabinet", agent.AddedAt, agent.LegacyV1));
            return result;
        }
    }

    /// <summary>Возвращает отображаемое имя доверенного агента по DID.</summary>
    /// <param name="did">DID агента.</param>
    /// <returns>Имя агента или null, если DID не найден в реестре.</returns>
    public string? FindName(string did)
    {
        lock (gate)
        {
            foreach (var item in deployment.Agents)
                if (string.Equals(item.Did, did, StringComparison.Ordinal)) return item.Name;
            foreach (var item in dynamicAgents)
                if (string.Equals(item.Did, did, StringComparison.Ordinal)) return item.Name;
            return null;
        }
    }

    /// <summary>Возвращает HTTPS-origin доверенного агента по DID.</summary>
    /// <param name="did">DID агента.</param>
    /// <returns>Канонический origin агента или null, если DID не найден в реестре.</returns>
    public string? FindUrl(string did)
    {
        lock (gate)
        {
            foreach (var item in deployment.Agents)
                if (string.Equals(item.Did, did, StringComparison.Ordinal)) return item.Url;
            foreach (var item in dynamicAgents)
                if (string.Equals(item.Did, did, StringComparison.Ordinal)) return item.Url;
            return null;
        }
    }

    /// <summary>
    /// Агенты для экрана входа. В публичном режиме узел не публикует ни настроенных,
    /// ни посещавших агентов: список хранится только в памяти браузера пользователя.
    /// Для локального встроенного интерфейса возвращаются настроенные локальные агенты.
    /// </summary>
    public IReadOnlyList<AgentHint> LoginAgents()
    {
        if (deployment.Public) return [];
        lock (gate)
        {
            var result = new List<AgentHint>(deployment.Agents.Count);
            foreach (var agent in deployment.Agents)
                result.Add(new AgentHint(agent.Name, agent.Url, string.Empty, agent.LegacyV1));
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
                    agent = new AgentHint(item.Name!, item.Url!, item.Did!, item.LegacyV1);
                    return true;
                }
            }
        }
        agent = default!;
        return false;
    }

    /// <summary>Проверяет, что DID является явно заданным владельцем узла.</summary>
    public bool IsOwnerDid(string did) =>
        !deployment.ViewerV2 || deployment.IsOwnerDid(did);

    /// <summary>Проверяет, что доверенный агент явно отмечен для совместимого входа /1.</summary>
    internal bool IsLegacyV1(string did)
    {
        if (!deployment.ViewerV2) return false;
        lock (gate)
        {
            return deployment.Agents.Any(a =>
                       a.LegacyV1 && string.Equals(a.Did, did, StringComparison.Ordinal))
                || dynamicAgents.Any(a =>
                       a.LegacyV1 && string.Equals(a.Did, did, StringComparison.Ordinal));
        }
    }

    /// <summary>Проверяет, что DID входит в список доверенных агентов входа, но не является владельцем.</summary>
    internal bool IsTrustedDid(string did)
    {
        if (!deployment.ViewerV2) return false;
        lock (gate)
        {
            return deployment.Agents.Any(a =>
                       !deployment.IsOwnerDid(a.Did) && string.Equals(a.Did, did, StringComparison.Ordinal))
                || dynamicAgents.Any(a => string.Equals(a.Did, did, StringComparison.Ordinal));
        }
    }

    /// <summary>Проверяет, сохраняет ли режим развёртывания допуск DID для активных сессий.</summary>
    /// <param name="did">DID владельца сессии.</param>
    /// <returns>Истина, если DID владелец или доверенный агент либо проверка доверия не применяется.</returns>
    internal bool AllowsSession(string did) => !deployment.ViewerV2 || IsOwnerDid(did) || IsTrustedDid(did);

    /// <summary>DID владельца узла, заданный в конфигурации.</summary>
    internal string OwnerDid => deployment.OwnerDid;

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
            var next = requests.Select(Clone).ToList();
            var existing = next.FirstOrDefault(r =>
                string.Equals(r.Url, origin, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                existing.Attempts++;
                existing.LastSeenAt = now;
                if (!TrySave(dynamicAgents, next, autoTrust)) return false;
                ReplaceRequests(next);
                return false;
            }
            if (next.Count >= MaxRequests)
                next.RemoveAt(0);
            next.Add(new StoredRequest
            {
                Url = origin,
                Attempts = 1,
                FirstSeenAt = now,
                LastSeenAt = now
            });
            if (!TrySave(dynamicAgents, next, autoTrust)) return false;
            ReplaceRequests(next);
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
    public (TrustedAgentInfo? Agent, string? Error) AddAgent(string? name, string? url, string? did,
        bool legacyV1 = false)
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
            if (deployment.IsOwnerDid(cleanDid) ||
                deployment.Agents.Any(a => string.Equals(a.Did, cleanDid, StringComparison.Ordinal)) ||
                dynamicAgents.Any(a => string.Equals(a.Did, cleanDid, StringComparison.Ordinal)))
                return (null, "did_exists");
            if (dynamicAgents.Count >= MaxDynamicAgents)
                return (null, "limit_reached");

            var added = new StoredAgent
            {
                Name = cleanName,
                Url = origin,
                Did = cleanDid,
                AddedAt = DateTimeOffset.UtcNow,
                LegacyV1 = legacyV1
            };
            var nextAgents = new List<StoredAgent>(dynamicAgents) { added };
            var nextRequests = requests
                .Where(r => !string.Equals(r.Url, origin, StringComparison.OrdinalIgnoreCase))
                .Select(Clone).ToList();
            if (!TrySave(nextAgents, nextRequests, autoTrust)) return (null, "storage_error");
            dynamicAgents.Add(added);
            ReplaceRequests(nextRequests);
            return (new TrustedAgentInfo(added.Name!, added.Url!, added.Did!, "cabinet", added.AddedAt,
                added.LegacyV1), null);
        }
    }

    /// <summary>Удаляет агента, добавленного через кабинет. Агенты из конфигурации не удаляются.</summary>
    public bool RemoveAgent(string? url) => TryRemoveAgent(url, out _);

    /// <summary>Удаляет агента и сообщает причину отказа, включая ошибку записи реестра.</summary>
    /// <param name="url">HTTPS-origin удаляемого агента.</param>
    /// <param name="error">Код ошибки: not_found или storage_error.</param>
    /// <returns>Истина, если запись реестра заменена и агент удалён.</returns>
    internal bool TryRemoveAgent(string? url, out string? error)
    {
        error = null;
        if (!Viewer.TryAgentOrigin(url?.Trim(), out var origin))
        {
            error = "not_found";
            return false;
        }
        lock (gate)
        {
            var index = dynamicAgents.FindIndex(a =>
                string.Equals(a.Url, origin, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                error = "not_found";
                return false;
            }
            var nextAgents = dynamicAgents.Where((_, i) => i != index).ToList();
            if (!TrySave(nextAgents, requests, autoTrust))
            {
                error = "storage_error";
                return false;
            }
            dynamicAgents.RemoveAt(index);
            return true;
        }
    }

    /// <summary>Скрывает запрос агента без добавления в доверенные.</summary>
    public bool DismissRequest(string? url)
    {
        if (!Viewer.TryAgentOrigin(url?.Trim(), out var origin)) return false;
        lock (gate)
        {
            if (!requests.Any(r => string.Equals(r.Url, origin, StringComparison.OrdinalIgnoreCase))) return false;
            var next = requests
                .Where(r => !string.Equals(r.Url, origin, StringComparison.OrdinalIgnoreCase))
                .Select(Clone).ToList();
            if (!TrySave(dynamicAgents, next, autoTrust)) return false;
            ReplaceRequests(next);
            return true;
        }
    }

    private static StoredRequest Clone(StoredRequest item) => new()
    {
        Url = item.Url,
        Attempts = item.Attempts,
        FirstSeenAt = item.FirstSeenAt,
        LastSeenAt = item.LastSeenAt
    };

    private void ReplaceRequests(List<StoredRequest> next)
    {
        requests.Clear();
        requests.AddRange(next);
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

    private bool TrySave(IReadOnlyList<StoredAgent> agents, IReadOnlyList<StoredRequest> storedRequests,
        bool nextAutoTrust)
    {
        var temp = path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var data = new StoredFile
            {
                Agents = agents.ToList(),
                Requests = storedRequests.ToList(),
                AutoTrust = nextAutoTrust
            };
            File.WriteAllText(temp, JsonSerializer.Serialize(data, Json));
            if (replaceFile != null)
            {
                if (!replaceFile(temp, path))
                {
                    try { if (File.Exists(temp)) File.Delete(temp); }
                    catch (Exception) { }
                    return false;
                }
            }
            else File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            try { if (File.Exists(temp)) File.Delete(temp); }
            catch (Exception) { }
            return false;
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
        public bool AutoTrust { get; set; }
    }

    private sealed class StoredAgent
    {
        public string? Name { get; set; }
        public string? Url { get; set; }
        public string? Did { get; set; }
        public DateTimeOffset AddedAt { get; set; }
        public bool LegacyV1 { get; set; }
    }

    private sealed class StoredRequest
    {
        public string? Url { get; set; }
        public int Attempts { get; set; }
        public DateTimeOffset FirstSeenAt { get; set; }
        public DateTimeOffset LastSeenAt { get; set; }
    }
}

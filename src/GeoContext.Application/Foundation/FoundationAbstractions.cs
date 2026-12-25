namespace GeoContext;

/// <summary>Хранилище версий, черновиков, контрагентов, политик по умолчанию и идемпотентности.</summary>
public interface IFoundationStore
{
    /// <summary>Читает все сохранённые версии информационных объектов.</summary>
    /// <returns>Массив версий.</returns>
    InformationObjectVersion[] ReadObjects();
    /// <summary>Находит точную версию.</summary>
    /// <param name="key">Адрес версии.</param>
    /// <returns>Версия либо null.</returns>
    InformationObjectVersion? Find(Address key);
    /// <summary>Находит все версии объекта по идентификатору.</summary>
    /// <param name="id">Идентификатор объекта.</param>
    /// <returns>Версии по возрастанию номера.</returns>
    InformationObjectVersion[] FindById(Guid id);
    /// <summary>Атомарно добавляет новые версии, не перезаписывая существующие.</summary>
    /// <param name="rows">Новые версии.</param>
    void Append(params InformationObjectVersion[] rows);
    /// <summary>Читает черновики.</summary>
    /// <returns>Массив черновиков.</returns>
    DraftObject[] ReadDrafts();
    /// <summary>Находит черновик.</summary>
    /// <param name="id">Идентификатор черновика.</param>
    /// <returns>Черновик либо null.</returns>
    DraftObject? FindDraft(Guid id);
    /// <summary>Создаёт или обновляет черновик.</summary>
    /// <param name="draft">Черновик.</param>
    void SaveDraft(DraftObject draft);
    /// <summary>Удаляет черновик.</summary>
    /// <param name="id">Идентификатор черновика.</param>
    void DeleteDraft(Guid id);
    /// <summary>Читает связи контрагентов.</summary>
    /// <returns>Массив связей.</returns>
    CounterpartyLink[] ReadLinks();
    /// <summary>Создаёт или обновляет связь контрагентов.</summary>
    /// <param name="link">Связь.</param>
    void SaveLink(CounterpartyLink link);
    /// <summary>Читает политику по умолчанию агента.</summary>
    /// <param name="did">DID агента.</param>
    /// <returns>Настройка либо null.</returns>
    AgentPolicyDefault? GetDefaultPolicy(string did);
    /// <summary>Сохраняет политику по умолчанию агента.</summary>
    /// <param name="policy">Настройка.</param>
    void SaveDefaultPolicy(AgentPolicyDefault policy);
    /// <summary>Читает служебное значение метаданных.</summary>
    /// <param name="key">Ключ.</param>
    /// <returns>Значение либо null.</returns>
    string? GetMetadata(string key);
    /// <summary>Сохраняет служебное значение метаданных.</summary>
    /// <param name="key">Ключ.</param>
    /// <param name="value">Значение.</param>
    void SetMetadata(string key, string value);
    /// <summary>Находит запись идемпотентности.</summary>
    /// <param name="owner">DID владельца.</param>
    /// <param name="operation">Операция.</param>
    /// <param name="key">Ключ идемпотентности.</param>
    /// <returns>Запись либо null.</returns>
    IdempotencyRecord? FindIdempotency(string owner, string operation, string key);
    /// <summary>Сохраняет запись идемпотентности.</summary>
    /// <param name="record">Запись.</param>
    void SaveIdempotency(IdempotencyRecord record);
}

/// <summary>Политика по умолчанию агента для будущих объектов.</summary>
/// <param name="Did">DID агента.</param>
/// <param name="Permissions">Матрица прав.</param>
/// <param name="Version">Версия настройки.</param>
/// <param name="UpdatedAt">Время изменения.</param>
public sealed record AgentPolicyDefault(string Did, Dictionary<string, bool> Permissions, int Version,
    DateTimeOffset UpdatedAt);

/// <summary>Сохранённый результат идемпотентной операции.</summary>
/// <param name="OwnerDid">DID владельца.</param>
/// <param name="Operation">Операция.</param>
/// <param name="Key">Ключ идемпотентности.</param>
/// <param name="RequestHash">Хеш тела запроса.</param>
/// <param name="StatusCode">HTTP-статус исходного ответа.</param>
/// <param name="ResponseBody">Сериализованный ответ.</param>
/// <param name="Location">Заголовок Location.</param>
/// <param name="CreatedAt">Время выполнения.</param>
public sealed record IdempotencyRecord(string OwnerDid, string Operation, string Key, string RequestHash,
    int StatusCode, string ResponseBody, string? Location, DateTimeOffset CreatedAt);

/// <summary>Вычисляет действующие права и видимость объектов для агента.</summary>
public sealed class FoundationAccess
{
    private readonly IFoundationStore store;
    private readonly string agentDid;
    private readonly CounterpartyLink[] links;
    private HashSet<Address>? referenced;

    /// <summary>Создаёт контекст доступа для агента.</summary>
    /// <param name="store">Хранилище.</param>
    /// <param name="agentDid">DID текущего агента.</param>
    public FoundationAccess(IFoundationStore store, string agentDid)
    {
        this.store = store;
        this.agentDid = agentDid;
        links = store.ReadLinks();
    }

    /// <summary>Текущий DID.</summary>
    public string AgentDid => agentDid;

    /// <summary>Проверяет, принадлежит ли версия хранилищу текущего агента.</summary>
    /// <param name="version">Версия.</param>
    /// <returns>Истина для собственного объекта.</returns>
    public bool IsOwn(InformationObjectVersion version) => version.HomeDid == agentDid;

    /// <summary>Проверяет активную связь с контрагентом.</summary>
    /// <param name="otherDid">DID контрагента.</param>
    /// <returns>Истина при активной связи.</returns>
    public bool HasActiveLink(string otherDid) =>
        otherDid != agentDid && links.Any(l => l.Active && l.Other(agentDid) == otherDid);

    /// <summary>Проверяет видимость версии по политике, связи и сохранённым ссылкам.</summary>
    /// <param name="version">Версия.</param>
    /// <returns>Истина, если объект можно показывать.</returns>
    public bool CanView(InformationObjectVersion version)
    {
        if (IsOwn(version)) return true;
        if (!version.Policy.Allows(Rights.View)) return false;
        if (HasActiveLink(version.HomeDid)) return true;
        if (version.Signatures.Any(s => s.SignerDid == agentDid)) return true;
        return Referenced().Contains(version.Key);
    }

    /// <summary>Проверяет право использования.</summary>
    /// <param name="version">Версия.</param>
    /// <returns>Истина, если можно использовать по ссылке.</returns>
    public bool CanUse(InformationObjectVersion version) =>
        IsOwn(version) || CanView(version) && version.Policy.Allows(Rights.Use);

    /// <summary>Проверяет право создания производных.</summary>
    /// <param name="version">Версия.</param>
    /// <returns>Истина, если можно создать производный объект.</returns>
    public bool CanDerive(InformationObjectVersion version) =>
        IsOwn(version) || CanView(version) && version.Policy.Allows(Rights.Derive);

    /// <summary>Проверяет право дополнения и создания новых версий.</summary>
    /// <param name="version">Версия.</param>
    /// <returns>Истина, если можно изменить объект.</returns>
    public bool CanSupplement(InformationObjectVersion version) =>
        IsOwn(version) || CanView(version) && version.Policy.Allows(Rights.Supplement);

    /// <summary>Возвращает действующую матрицу прав и её основание.</summary>
    /// <param name="version">Версия.</param>
    /// <returns>Матрица прав.</returns>
    public RightsView RightsFor(InformationObjectVersion version)
    {
        var permissions = new Dictionary<string, bool>(version.Policy.Permissions, StringComparer.Ordinal);
        foreach (var right in Rights.Base)
            permissions[right] = IsOwn(version) || CanView(version) && version.Policy.Allows(right);
        return new RightsView(permissions, IsOwn(version) ? "author" : "policy");
    }

    /// <summary>Права для собственного черновика.</summary>
    /// <param name="draft">Черновик.</param>
    /// <returns>Матрица прав автора.</returns>
    public RightsView RightsFor(DraftObject draft)
    {
        var permissions = new Dictionary<string, bool>(draft.Policy.Permissions, StringComparer.Ordinal);
        foreach (var right in Rights.Base) permissions[right] = true;
        return new RightsView(permissions, "author");
    }

    /// <summary>Требует видимость; скрытый объект не раскрывает существование.</summary>
    /// <param name="version">Версия.</param>
    public void RequireView(InformationObjectVersion version)
    {
        if (!CanView(version)) throw FoundationException.NotFound();
    }

    /// <summary>Требует право использования.</summary>
    /// <param name="version">Версия.</param>
    public void RequireUse(InformationObjectVersion version)
    {
        RequireView(version);
        if (!CanUse(version)) throw FoundationException.Forbidden("Политика не разрешает использовать объект.");
    }

    /// <summary>Требует право создания производных.</summary>
    /// <param name="version">Версия.</param>
    public void RequireDerive(InformationObjectVersion version)
    {
        RequireView(version);
        if (!CanDerive(version)) throw FoundationException.Forbidden("Политика не разрешает создавать производные.");
    }

    /// <summary>Требует право дополнения.</summary>
    /// <param name="version">Версия.</param>
    public void RequireSupplement(InformationObjectVersion version)
    {
        RequireView(version);
        if (!CanSupplement(version)) throw FoundationException.Forbidden("Политика не разрешает дополнять объект.");
    }

    /// <summary>Загружает точную версию и проверяет вид и видимость.</summary>
    /// <param name="key">Адрес версии.</param>
    /// <param name="type">Ожидаемый вид либо null.</param>
    /// <returns>Видимая версия.</returns>
    public InformationObjectVersion Require(Address key, string? type = null)
    {
        var version = store.Find(key);
        if (version == null || type != null && version.Type != type || !CanView(version))
            throw FoundationException.NotFound();
        return version;
    }

    private HashSet<Address> Referenced()
    {
        if (referenced != null) return referenced;
        var all = store.ReadObjects();
        var byKey = all.ToDictionary(x => x.Key);
        var result = new HashSet<Address>();
        var queue = new Queue<Address>();
        foreach (var own in all.Where(x => x.HomeDid == agentDid))
            if (result.Add(own.Key)) queue.Enqueue(own.Key);
        while (queue.TryDequeue(out var key))
        {
            if (!byKey.TryGetValue(key, out var version)) continue;
            foreach (var link in version.Links)
                if (result.Add(link)) queue.Enqueue(link);
        }
        referenced = result;
        return referenced;
    }
}

namespace GeoContext;

/// <summary>Наполнение синтетическим набором данных для агента.</summary>
public interface ISyntheticDatasetSeeder
{
    /// <summary>Создаёт набор один раз и возвращает сводку.</summary>
    /// <param name="agentDid">DID агента сеанса.</param>
    /// <returns>Сводка набора.</returns>
    SeedResult Ensure(string agentDid);
}

/// <summary>Сервис информационных объектов, политик, авторства, исследования, запуска и отчёта.</summary>
public sealed partial class FoundationService
{
    private const int DefaultLimit = 20;
    private const int MaxLimit = 100;
    private readonly IFoundationStore store;
    private readonly IObjectSignatureService signatures;
    private readonly IObjectTypeCatalog catalog;
    private readonly IResearchRunner runner;
    private readonly ISyntheticDatasetSeeder? syntheticSeeder;

    /// <summary>Создаёт сервис с портами хранения, подписи, видов объектов и исполнителя.</summary>
    /// <param name="store">Хранилище.</param>
    /// <param name="signatures">Сервис подписи и проверки.</param>
    /// <param name="catalog">Реестр видов объектов; по умолчанию базовые виды первого этапа.</param>
    /// <param name="runner">Исполнитель запуска; по умолчанию детерминированный учебный.</param>
    /// <param name="idempotency">Сервис идемпотентности; по умолчанию поверх того же хранилища.</param>
    /// <param name="syntheticSeeder">Необязательный наполнитель синтетического набора.</param>
    public FoundationService(IFoundationStore store, IObjectSignatureService signatures,
        IObjectTypeCatalog? catalog = null, IResearchRunner? runner = null, IdempotencyService? idempotency = null,
        ISyntheticDatasetSeeder? syntheticSeeder = null)
    {
        this.store = store;
        this.signatures = signatures;
        this.catalog = catalog ?? ObjectTypeCatalog.CreateDefault();
        this.runner = runner ?? new DeterministicResearchRunner();
        Idempotency = idempotency ?? new IdempotencyService(store);
        this.syntheticSeeder = syntheticSeeder;
    }

    /// <summary>Сервис идемпотентности для изменяющих операций.</summary>
    public IdempotencyService Idempotency { get; }

    private FoundationAccess Access(string agentDid) => new(store, agentDid);

    private void EnsureSeed(string agentDid) => syntheticSeeder?.Ensure(agentDid);

    /// <summary>Создаёт набор данных для demonstration/тестов через сервис.</summary>
    /// <param name="did">DID агента.</param>
    /// <returns>Сводка.</returns>
    public SeedResult EnsureSyntheticData(string did) =>
        syntheticSeeder?.Ensure(did) ?? throw FoundationException.Validation("Синтетический набор не настроен.");
}

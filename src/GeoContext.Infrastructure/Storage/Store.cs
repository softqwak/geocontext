using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Text;

namespace GeoContext;

/// <summary>Сессии и защита обмена от повторов.</summary>
/// <param name="options">Настройки SQLite.</param>
public sealed class Store(DbContextOptions<Store> options) : DbContext(options)
{
    /// <summary>Действующие и ожидающие очистки сессии.</summary>
    public DbSet<Ticket> Tickets => Set<Ticket>();
    /// <summary>Погашенные одноразовые значения.</summary>
    public DbSet<UsedNonce> Nonces => Set<UsedNonce>();
    /// <summary>Незавершённые попытки входа.</summary>
    public DbSet<LoginAttempt> Attempts => Set<LoginAttempt>();
    /// <summary>Незавершённые попытки входа VIEWER-ASSERTION/2.</summary>
    public DbSet<LoginAttemptV2> AttemptsV2 => Set<LoginAttemptV2>();
    /// <summary>Связывает попытки входа /2 с таблицей, созданной миграцией для существующих баз.</summary>
    /// <param name="modelBuilder">Построитель модели EF Core.</param>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LoginAttemptV2>().ToTable("LoginAttemptsV2");
    }

    /// <summary>Создаёт случайный секрет.</summary>
    /// <returns>256 бит в шестнадцатеричном виде.</returns>
    public static string Token() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
    /// <summary>Вычисляет ключ поиска без записи секрета.</summary>
    /// <param name="token">Исходное значение.</param>
    /// <returns>SHA-256 в hex.</returns>
    public static string Digest(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Обновляет существующую базу 0.1 без пересоздания таблиц.</summary>
    /// <exception cref="InvalidOperationException">Открыта более новая схема.</exception>
    public void Upgrade()
    {
        Database.EnsureCreated();
        using var tx = Database.BeginTransaction();
        var version = Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single();
        if (version > 8) throw new InvalidOperationException("Unsupported session schema");
        if (version < 2)
        {
            Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_Tickets_Expires ON Tickets(Expires)");
            Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_Nonces_Expires ON Nonces(Expires)");
            Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_Attempts_Expires ON Attempts(Expires)");
            Database.ExecuteSqlRaw("PRAGMA user_version=2");
        }
        if (version < 3)
        {
            Database.ExecuteSqlRaw("""
                CREATE TABLE Revisions(
                    Owner TEXT NOT NULL, ObjectId TEXT NOT NULL, Version INTEGER NOT NULL,
                    Body TEXT NOT NULL, PRIMARY KEY(Owner, ObjectId, Version))
                """);
            Database.ExecuteSqlRaw("PRAGMA user_version=3");
        }
        if (version < 4)
        {
            Database.ExecuteSqlRaw("""
                CREATE TABLE IF NOT EXISTS DocumentIndex(
                    Owner TEXT NOT NULL, ObjectId TEXT NOT NULL, Version INTEGER NOT NULL,
                    State TEXT NOT NULL, JobId TEXT NULL, IndexVersion TEXT NULL, Error TEXT NULL,
                    Updated TEXT NOT NULL, PRIMARY KEY(Owner, ObjectId, Version))
                """);
            Database.ExecuteSqlRaw("PRAGMA user_version=4");
        }
        if (version < 5)
        {
            Database.ExecuteSqlRaw("""
                CREATE TABLE IF NOT EXISTS ObjectDrafts(
                    Id TEXT PRIMARY KEY, Type TEXT NOT NULL, CreatorDid TEXT NOT NULL,
                    Body TEXT NOT NULL, CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL)
                """);
            Database.ExecuteSqlRaw("""
                CREATE TABLE IF NOT EXISTS CounterpartyLinks(
                    AgentA TEXT NOT NULL, AgentB TEXT NOT NULL, Status TEXT NOT NULL,
                    CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL, PRIMARY KEY(AgentA, AgentB))
                """);
            Database.ExecuteSqlRaw("""
                CREATE TABLE IF NOT EXISTS AgentPolicyDefaults(
                    Did TEXT PRIMARY KEY, Permissions TEXT NOT NULL, Version INTEGER NOT NULL,
                    UpdatedAt TEXT NOT NULL)
                """);
            Database.ExecuteSqlRaw("""
                CREATE TABLE IF NOT EXISTS Idempotency(
                    OwnerDid TEXT NOT NULL, Operation TEXT NOT NULL, Key TEXT NOT NULL,
                    RequestHash TEXT NOT NULL, StatusCode INTEGER NOT NULL, Body TEXT NOT NULL,
                    Location TEXT NULL, CreatedAt TEXT NOT NULL, PRIMARY KEY(OwnerDid, Operation, Key))
                """);
            Database.ExecuteSqlRaw("""
                CREATE TABLE IF NOT EXISTS FoundationMetadata(
                    Key TEXT PRIMARY KEY, Value TEXT NOT NULL)
                """);
            Database.ExecuteSqlRaw("PRAGMA user_version=5");
        }
        if (version < 6)
        {
            Database.ExecuteSqlRaw("""
                CREATE TABLE IF NOT EXISTS AccountSettings(
                    Key TEXT PRIMARY KEY, Version INTEGER NOT NULL, Body TEXT NOT NULL, UpdatedAt TEXT NOT NULL)
                """);
            Database.ExecuteSqlRaw("PRAGMA user_version=6");
        }
        if (version < 7)
        {
            Database.ExecuteSqlRaw("""
                CREATE TABLE IF NOT EXISTS LoginAttemptsV2(
                    Id TEXT PRIMARY KEY, BrowserHash TEXT NOT NULL, AgentOrigin TEXT NOT NULL,
                    ExpectedAgentDid TEXT NOT NULL, ServiceDid TEXT NOT NULL, Callback TEXT NOT NULL,
                    ExchangePath TEXT NOT NULL, ChallengeHash TEXT NOT NULL, RequestHash TEXT NOT NULL,
                    RequestExpires INTEGER NOT NULL, Expires INTEGER NOT NULL)
                """);
            Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_AttemptsV2_Expires ON LoginAttemptsV2(Expires)");
            Database.ExecuteSqlRaw("PRAGMA user_version=7");
        }
        if (version < 8)
        {
            // Сохраняем исходную историю в Revisions. Объекты v2 имеют отдельные подписи и политики.
            Database.ExecuteSqlRaw("""
                CREATE TABLE IF NOT EXISTS InformationObjects(
                    ObjectId TEXT NOT NULL, Version INTEGER NOT NULL, Type TEXT NOT NULL, HomeDid TEXT NOT NULL,
                    Body TEXT NOT NULL, PayloadHash TEXT NOT NULL, PreviousVersion INTEGER NULL,
                    CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL,
                    DerivedFromId TEXT NULL, DerivedFromVersion INTEGER NULL,
                    PRIMARY KEY(ObjectId, Version))
                """);
            Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_InformationObjects_Type ON InformationObjects(Type)");
            Database.ExecuteSqlRaw("ALTER TABLE InformationObjects RENAME COLUMN Version TO VersionId");
            Database.ExecuteSqlRaw("ALTER TABLE InformationObjects RENAME COLUMN PreviousVersion TO PreviousVersionId");
            Database.ExecuteSqlRaw("ALTER TABLE InformationObjects RENAME COLUMN DerivedFromVersion TO DerivedFromVersionId");
            // SQLite хранит UUID как TEXT в прежних столбцах с INTEGER affinity.
            // Один локальный преемник и один корень защищают от конкурентной записи.
            Database.ExecuteSqlRaw("""
                CREATE UNIQUE INDEX IF NOT EXISTS IX_InformationObjects_Previous
                ON InformationObjects(ObjectId, IFNULL(PreviousVersionId, 0))
                """);
            Database.ExecuteSqlRaw("""
                CREATE UNIQUE INDEX IF NOT EXISTS IX_InformationObjects_Uuid
                ON InformationObjects(VersionId) WHERE typeof(VersionId) = 'text'
                """);
            Database.ExecuteSqlRaw("PRAGMA user_version=8");
        }
        tx.Commit();
    }

    /// <summary>Начинает вход и удаляет истёкшие записи.</summary>
    /// <param name="state">Состояние возврата.</param>
    /// <param name="browser">Секрет cookie.</param>
    /// <param name="now">Время Unix.</param>
    /// <returns>Ложь, если уже есть 1024 незавершённые попытки.</returns>
    public bool Begin(string state, string browser, long now)
    {
        using var tx = Database.BeginTransaction();
        Attempts.Where(x => x.Expires <= now).ExecuteDelete();
        Tickets.Where(x => x.Expires <= now).ExecuteDelete();
        Nonces.Where(x => x.Expires <= now).ExecuteDelete();
        if (Attempts.Count() >= 1024)
        {
            tx.Commit();
            return false;
        }
        Attempts.Add(new(Digest(state + ":" + browser), now + 300));
        SaveChanges();
        tx.Commit();
        return true;
    }

    /// <summary>Атомарно погашает состояние и nonce.</summary>
    /// <param name="state">Состояние возврата.</param>
    /// <param name="browser">Секрет cookie.</param>
    /// <param name="proof">Проверенная подпись.</param>
    /// <param name="now">Время Unix.</param>
    /// <returns>Секрет сессии либо null при отказе.</returns>
    public string? Exchange(string state, string browser, Verified proof, long now)
    {
        var id = Digest(state + ":" + browser);
        using var tx = Database.BeginTransaction();
        if (Attempts.Where(x => x.Id == id && x.Expires > now).ExecuteDelete() != 1) return null;
        var token = Token();
        Nonces.Add(new(proof.Subject + ":" + proof.Nonce, proof.Expires + 60));
        Tickets.Add(new(Digest(token), proof.Subject, now + 1800));
        try { SaveChanges(); }
        catch (DbUpdateException e) when (e.InnerException is SqliteException { SqliteErrorCode: 19 }) { return null; }
        tx.Commit();
        return token;
    }

    /// <summary>Начинает попытку входа /1 для явно отмеченного legacy-агента в публичном режиме.</summary>
    /// <param name="state">Случайный state.</param>
    /// <param name="browser">Секрет cookie браузера.</param>
    /// <param name="agentOrigin">HTTPS-origin агента.</param>
    /// <param name="expectedAgentDid">Ожидаемый DID агента.</param>
    /// <param name="serviceDid">DID сервиса.</param>
    /// <param name="callback">Адрес возврата кабинета.</param>
    /// <param name="exchangePath">Путь обмена утверждения.</param>
    /// <param name="now">Время Unix.</param>
    /// <returns>Истина, если попытка сохранена.</returns>
    public bool BeginLegacyV2(string state, string browser, string agentOrigin, string expectedAgentDid,
        string serviceDid, string callback, string exchangePath, long now)
    {
        using var tx = Database.BeginTransaction();
        AttemptsV2.Where(x => x.Expires <= now).ExecuteDelete();
        Tickets.Where(x => x.Expires <= now).ExecuteDelete();
        Nonces.Where(x => x.Expires <= now).ExecuteDelete();
        if (AttemptsV2.Count() >= 1024)
        {
            tx.Commit();
            return false;
        }
        AttemptsV2.Add(new LoginAttemptV2(Digest(state), Digest(browser), agentOrigin,
            expectedAgentDid, serviceDid, callback, exchangePath, "", "", now + 300, now + 300));
        SaveChanges();
        tx.Commit();
        return true;
    }

    /// <summary>Погашает попытку /1 для legacy-агента и выдаёт сессию.</summary>
    /// <param name="state">State из callback.</param>
    /// <param name="browser">Секрет cookie браузера.</param>
    /// <param name="proof">Проверенное утверждение /1.</param>
    /// <param name="serviceDid">DID сервиса.</param>
    /// <param name="callback">Адрес возврата кабинета.</param>
    /// <param name="exchangePath">Путь обмена утверждения.</param>
    /// <param name="now">Время Unix.</param>
    /// <param name="sessionTtlSeconds">Срок сессии.</param>
    /// <returns>Токен сессии или null.</returns>
    public string? ExchangeLegacyV2(string? state, string? browser, Verified proof, string serviceDid,
        string callback, string exchangePath, long now, int sessionTtlSeconds)
    {
        if (state is null || browser is null) return null;
        using var tx = Database.BeginTransaction();
        var deleted = AttemptsV2.Where(x =>
            x.Id == Digest(state) && x.BrowserHash == Digest(browser) && x.Expires > now &&
            x.ExpectedAgentDid == proof.Subject && x.ServiceDid == serviceDid &&
            x.Callback == callback && x.ExchangePath == exchangePath &&
            x.ChallengeHash == "" && x.RequestHash == "").ExecuteDelete();
        if (deleted != 1) return null;
        var token = Token();
        Nonces.Add(new(proof.Subject + ":" + proof.Nonce, proof.Expires + 60));
        Tickets.Add(new(Digest(token), proof.Subject, now + sessionTtlSeconds));
        try { SaveChanges(); }
        catch (DbUpdateException e) when (e.InnerException is SqliteException { SqliteErrorCode: 19 }) { return null; }
        tx.Commit();
        return token;
    }

    /// <summary>Начинает попытку входа /2 и очищает истёкшие записи.</summary>
    /// <param name="attempt">Новая попытка с привязками.</param>
    /// <param name="now">Время Unix.</param>
    /// <returns>Ложь, если уже есть 1024 активные попытки.</returns>
    public bool BeginV2(LoginAttemptV2 attempt, long now)
    {
        using var tx = Database.BeginTransaction();
        AttemptsV2.Where(x => x.Expires <= now).ExecuteDelete();
        Tickets.Where(x => x.Expires <= now).ExecuteDelete();
        Nonces.Where(x => x.Expires <= now).ExecuteDelete();
        if (AttemptsV2.Count() >= 1024)
        {
            tx.Commit();
            return false;
        }
        AttemptsV2.Add(attempt);
        SaveChanges();
        tx.Commit();
        return true;
    }

    /// <summary>Ищет неистёкшую попытку входа /2 по state.</summary>
    /// <param name="state">Значение state из браузера.</param>
    /// <param name="now">Время Unix.</param>
    /// <returns>Попытка либо null.</returns>
    public LoginAttemptV2? FindAttemptV2(string? state, long now) => state is null ? null :
        AttemptsV2.AsNoTracking().SingleOrDefault(x => x.Id == Digest(state) && x.Expires > now);

    /// <summary>Атомарно погашает попытку /2, state, challenge и nonce и выдаёт сессию.</summary>
    /// <param name="state">Значение state.</param>
    /// <param name="browser">Секрет cookie попытки.</param>
    /// <param name="proof">Проверенное утверждение.</param>
    /// <param name="now">Время Unix.</param>
    /// <param name="sessionTtlSeconds">Срок сессии в секундах.</param>
    /// <returns>Секрет сессии либо null при отказе или повторе.</returns>
    public string? ExchangeV2(string? state, string? browser, VerifiedV2 proof, long now, int sessionTtlSeconds)
    {
        if (state is null || browser is null) return null;
        var id = Digest(state);
        var browserHash = Digest(browser);
        using var tx = Database.BeginTransaction();
        var deleted = AttemptsV2.Where(x => x.Id == id && x.BrowserHash == browserHash && x.Expires > now &&
            x.ExpectedAgentDid == proof.AgentDid && x.ServiceDid == proof.ServiceDid &&
            x.Callback == proof.Callback && x.ExchangePath == proof.ExchangePath &&
            x.ChallengeHash == proof.ChallengeHash && x.RequestHash == proof.RequestHash &&
            x.RequestExpires == proof.RequestExpires).ExecuteDelete();
        if (deleted != 1) return null;
        var token = Token();
        Nonces.Add(new(proof.AgentDid + ":" + proof.Nonce, proof.Expires + 60));
        Tickets.Add(new(Digest(token), proof.Subject, now + sessionTtlSeconds));
        try { SaveChanges(); }
        catch (DbUpdateException e) when (e.InnerException is SqliteException { SqliteErrorCode: 19 }) { return null; }
        tx.Commit();
        return token;
    }

    /// <summary>Ищет неистёкшую сессию.</summary>
    /// <param name="token">Секрет cookie.</param>
    /// <param name="now">Время Unix.</param>
    /// <returns>Сессия или null.</returns>
    public Ticket? Read(string? token, long now) => token is null ? null :
        Tickets.AsNoTracking().SingleOrDefault(x => x.Id == Digest(token) && x.Expires > now);

    /// <summary>Загружает либо создаёт постоянный ключ узла.</summary>
    /// <param name="path">Путь PKCS#8.</param>
    /// <returns>Ключ P-256; владелец должен освободить его.</returns>
    public static ECDsa LoadServiceKey(string path)
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (!File.Exists(path))
        {
            var temp = path + "." + Token();
            File.WriteAllBytes(temp, key.ExportPkcs8PrivateKey());
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temp, path);
        }
        key.ImportPkcs8PrivateKey(File.ReadAllBytes(path), out _);
        return key;
    }

    /// <summary>Загружает либо создаёт постоянный ключ узла и возвращает его DID.</summary>
    /// <param name="path">Путь PKCS#8.</param>
    /// <returns>DID узла.</returns>
    public static string ServiceDid(string path)
    {
        using var key = LoadServiceKey(path);
        return Viewer.Did(key);
    }
}

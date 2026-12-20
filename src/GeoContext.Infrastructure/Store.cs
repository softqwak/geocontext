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
        if (version > 4) throw new InvalidOperationException("Unsupported session schema");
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

    /// <summary>Ищет неистёкшую сессию.</summary>
    /// <param name="token">Секрет cookie.</param>
    /// <param name="now">Время Unix.</param>
    /// <returns>Сессия или null.</returns>
    public Ticket? Read(string? token, long now) => token is null ? null :
        Tickets.AsNoTracking().SingleOrDefault(x => x.Id == Digest(token) && x.Expires > now);

    /// <summary>Загружает либо создаёт постоянный ключ узла.</summary>
    /// <param name="path">Путь PKCS#8.</param>
    /// <returns>DID узла.</returns>
    public static string ServiceDid(string path)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        if (!File.Exists(path))
        {
            var temp = path + "." + Token();
            File.WriteAllBytes(temp, key.ExportPkcs8PrivateKey());
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(temp, path);
        }
        key.ImportPkcs8PrivateKey(File.ReadAllBytes(path), out _);
        return Viewer.Did(key);
    }
}

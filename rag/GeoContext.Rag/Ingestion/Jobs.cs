using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace GeoContext.Rag;

/// <summary>Сохранённое задание индексации.</summary>
public sealed class JobRecord
{
    /// <summary>Идентификатор задания.</summary>
    public string Id { get; set; } = "";
    /// <summary>Ключ владельца.</summary>
    public string OwnerKey { get; set; } = "";
    /// <summary>Адрес версии документа.</summary>
    public string DocAddress { get; set; } = "";
    /// <summary>queued, running, done или error.</summary>
    public string State { get; set; } = "queued";
    /// <summary>Обработано чанков.</summary>
    public int ChunksDone { get; set; }
    /// <summary>Всего чанков.</summary>
    public int ChunksTotal { get; set; }
    /// <summary>Текст ошибки без содержимого документа.</summary>
    public string? Error { get; set; }
    /// <summary>Время обновления Unix.</summary>
    public double UpdatedAt { get; set; }
    /// <summary>Полезная нагрузка задания.</summary>
    public JobPayload Payload { get; set; } = new();

    /// <summary>Представление для HTTP-контракта.</summary>
    public object Public() => new
    {
        id = Id, state = State, chunks_done = ChunksDone, chunks_total = ChunksTotal, error = Error, updated_at = UpdatedAt
    };
}

/// <summary>Данные задания индексации.</summary>
public sealed class JobPayload
{
    /// <summary>Метаданные документа.</summary>
    public DocMeta Doc { get; set; } = new();
    /// <summary>Относительный путь к оригиналу.</summary>
    public string Path { get; set; } = "";
    /// <summary>Ключ владельца.</summary>
    public string OwnerKey { get; set; } = "";
}

/// <summary>Очередь заданий в SQLite; переживает перезапуск процесса.</summary>
public sealed class JobStore
{
    private readonly string connectionString;
    private readonly object sync = new();

    /// <summary>Открывает базу и возвращает прерванные задания в очередь.</summary>
    public JobStore(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = System.IO.Path.Combine(dataDir, "jobs.db"), Pooling = false
        }.ToString();
        using var db = Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS jobs(
                id TEXT PRIMARY KEY, owner_key TEXT NOT NULL, doc_address TEXT NOT NULL,
                state TEXT NOT NULL, chunks_done INTEGER NOT NULL DEFAULT 0,
                chunks_total INTEGER NOT NULL DEFAULT 0, error TEXT, updated_at REAL NOT NULL,
                payload TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS ix_jobs_state ON jobs(state, updated_at);
            """;
        cmd.ExecuteNonQuery();
        using var reset = db.CreateCommand();
        reset.CommandText = "UPDATE jobs SET state='queued', updated_at=$now WHERE state='running'";
        reset.Parameters.AddWithValue("$now", Now());
        reset.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        db.Open();
        return db;
    }

    private static double Now() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    /// <summary>Добавляет задание в очередь.</summary>
    public JobRecord Enqueue(string id, string ownerKey, string docAddress, JobPayload payload)
    {
        lock (sync)
        {
            using var db = Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                INSERT INTO jobs(id, owner_key, doc_address, state, updated_at, payload)
                VALUES($id, $owner, $address, 'queued', $now, $payload)
                """;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$owner", ownerKey);
            cmd.Parameters.AddWithValue("$address", docAddress);
            cmd.Parameters.AddWithValue("$now", Now());
            cmd.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(payload, Json.Options));
            cmd.ExecuteNonQuery();
        }
        return Get(id)!;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, PropertyNameCaseInsensitive = true
    };

    private static class Json { public static readonly JsonSerializerOptions Options = JsonOptions; }

    /// <summary>Читает задание по идентификатору.</summary>
    public JobRecord? Get(string id)
    {
        lock (sync)
        {
            using var db = Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT * FROM jobs WHERE id=$id";
            cmd.Parameters.AddWithValue("$id", id);
            using var reader = cmd.ExecuteReader();
            return reader.Read() ? Read(reader) : null;
        }
    }

    private static JobRecord Read(SqliteDataReader reader) => new()
    {
        Id = reader.GetString(reader.GetOrdinal("id")),
        OwnerKey = reader.GetString(reader.GetOrdinal("owner_key")),
        DocAddress = reader.GetString(reader.GetOrdinal("doc_address")),
        State = reader.GetString(reader.GetOrdinal("state")),
        ChunksDone = reader.GetInt32(reader.GetOrdinal("chunks_done")),
        ChunksTotal = reader.GetInt32(reader.GetOrdinal("chunks_total")),
        Error = reader.IsDBNull(reader.GetOrdinal("error")) ? null : reader.GetString(reader.GetOrdinal("error")),
        UpdatedAt = reader.GetDouble(reader.GetOrdinal("updated_at")),
        Payload = JsonSerializer.Deserialize<JobPayload>(reader.GetString(reader.GetOrdinal("payload")), Json.Options) ?? new()
    };

    /// <summary>Атомарно забирает первое задание из очереди.</summary>
    public JobRecord? ClaimNext()
    {
        lock (sync)
        {
            using var db = Open();
            JobRecord? job;
            using (var select = db.CreateCommand())
            {
                select.CommandText = "SELECT * FROM jobs WHERE state='queued' ORDER BY updated_at LIMIT 1";
                using var reader = select.ExecuteReader();
                job = reader.Read() ? Read(reader) : null;
            }
            if (job == null) return null;
            using var update = db.CreateCommand();
            update.CommandText = "UPDATE jobs SET state='running', updated_at=$now WHERE id=$id";
            update.Parameters.AddWithValue("$now", Now());
            update.Parameters.AddWithValue("$id", job.Id);
            update.ExecuteNonQuery();
            job.State = "running";
            return job;
        }
    }

    /// <summary>Обновляет прогресс и состояние задания.</summary>
    public void Update(string id, string? state = null, int? chunksDone = null, int? chunksTotal = null, string? error = null)
    {
        lock (sync)
        {
            using var db = Open();
            using var cmd = db.CreateCommand();
            var fields = new List<string> { "updated_at=$now" };
            cmd.Parameters.AddWithValue("$now", Now());
            if (state != null) { fields.Add("state=$state"); cmd.Parameters.AddWithValue("$state", state); }
            if (chunksDone != null) { fields.Add("chunks_done=$done"); cmd.Parameters.AddWithValue("$done", chunksDone.Value); }
            if (chunksTotal != null) { fields.Add("chunks_total=$total"); cmd.Parameters.AddWithValue("$total", chunksTotal.Value); }
            if (error != null) { fields.Add("error=$error"); cmd.Parameters.AddWithValue("$error", error); }
            cmd.CommandText = $"UPDATE jobs SET {string.Join(", ", fields)} WHERE id=$id";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>Число ожидающих и выполняемых заданий.</summary>
    public (int Pending, int Running) Counts()
    {
        lock (sync)
        {
            using var db = Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT state, COUNT(*) FROM jobs GROUP BY state";
            int pending = 0, running = 0;
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (reader.GetString(0) == "queued") pending = reader.GetInt32(1);
                if (reader.GetString(0) == "running") running = reader.GetInt32(1);
            }
            return (pending, running);
        }
    }
}

/// <summary>JSONL-журнал без текстов документов, вопросов и ответов.</summary>
public sealed class JsonlLogger(string? logDir)
{
    private readonly object sync = new();

    /// <summary>Дописывает событие в файл потока.</summary>
    public void Write(string stream, object record)
    {
        if (string.IsNullOrWhiteSpace(logDir)) return;
        Directory.CreateDirectory(logDir);
        var payload = new Dictionary<string, object?> { ["ts"] = DateTime.UtcNow.ToString("O") };
        foreach (var property in record.GetType().GetProperties())
            payload[ToSnake(property.Name)] = property.GetValue(record);
        var line = JsonSerializer.Serialize(payload, new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        var path = System.IO.Path.Combine(logDir, $"{stream}-{DateTime.UtcNow:yyyyMMdd}.jsonl");
        lock (sync) File.AppendAllText(path, line + "\n", new UTF8Encoding(false));
    }

    private static string ToSnake(string name)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsUpper(name[i]) && i > 0) builder.Append('_');
            builder.Append(char.ToLowerInvariant(name[i]));
        }
        return builder.ToString();
    }
}

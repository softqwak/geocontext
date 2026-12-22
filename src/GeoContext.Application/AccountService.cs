using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GeoContext;

/// <summary>Сценарии личного кабинета: личная статистика и настройки локального RAG.</summary>
public sealed class AccountService(
    IFoundationStore foundation,
    IAccountSettingsStore settings,
    IDocumentStorage documents,
    RagSettings rag)
{
    private const string RagConfigKey = "rag.config";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly string[] RagFieldOrder =
    [
        "enabled", "searchMode", "topK", "threshold", "chunkSize", "chunkOverlap",
        "embeddingModel", "generationModel", "provider", "monthlyLimit", "onLimit"
    ];
    private static readonly HashSet<string> ReindexFields = new(StringComparer.Ordinal)
    {
        "chunkSize", "chunkOverlap", "embeddingModel", "provider"
    };

    /// <summary>Возвращает сохранённую конфигурацию RAG или создаёт начальную.</summary>
    /// <returns>Действующая конфигурация.</returns>
    public AccountRagConfig GetRagConfig()
    {
        var stored = settings.Get(RagConfigKey);
        if (stored != null)
        {
            try
            {
                var config = JsonSerializer.Deserialize<AccountRagConfig>(stored.Body, Json);
                if (config != null) return config;
            }
            catch (JsonException)
            {
                // Повреждённая запись заменяется начальной конфигурацией.
            }
        }
        var initial = DefaultRagConfig();
        Save(initial);
        return initial;
    }

    /// <summary>Проверяет и сохраняет конфигурацию RAG с контролем версии.</summary>
    /// <param name="actorDid">DID владельца, изменившего настройки.</param>
    /// <param name="input">Новые значения полей.</param>
    /// <returns>Сохранённая конфигурация и признаки переиндексации.</returns>
    public AccountRagUpdateResult UpdateRagConfig(string actorDid, RagConfigUpdate input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var current = GetRagConfig();
        if (input.Version is null or < 1 || input.Version != current.Version)
            throw FoundationException.Conflict("Конфигурация RAG уже изменена. Загрузите актуальные значения.", "conflict");

        var errors = Validate(input, out var monthlyLimit);
        if (errors.Count != 0)
            throw FoundationException.Validation("Проверьте поля конфигурации RAG.", errors);

        var next = new AccountRagConfig(
            current.Version,
            input.Enabled!.Value,
            input.SearchMode!,
            input.TopK!.Value,
            input.Threshold!.Value,
            input.ChunkSize!.Value,
            input.ChunkOverlap!.Value,
            input.EmbeddingModel!.Trim(),
            input.GenerationModel!.Trim(),
            input.Provider!.Trim(),
            monthlyLimit,
            input.OnLimit!,
            current.UpdatedAt);

        var changed = ChangedFields(current, next);
        if (changed.Count == 0)
            return new AccountRagUpdateResult(current, [], false, null);

        var saved = next with { Version = current.Version + 1, UpdatedAt = DateTimeOffset.UtcNow };
        Save(saved);
        var reindex = changed.Where(ReindexFields.Contains).ToArray();
        var reason = reindex.Length == 0 ? null : "Изменены параметры индексации: " + string.Join(", ", reindex) + ".";
        return new AccountRagUpdateResult(saved, changed, reindex.Length > 0, reason);
    }

    /// <summary>Строит личную статистику владельца за период.</summary>
    /// <param name="did">DID текущего агента.</param>
    /// <param name="period">Код периода: 7d, 30d или all.</param>
    /// <param name="timezone">Часовой пояс пользователя.</param>
    /// <returns>Персональная статистика.</returns>
    public PersonalStats GetStats(string did, string? period, string? timezone)
    {
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        if (period is not ("7d" or "30d" or "all")) errors["period"] = "Период должен быть 7d, 30d или all.";
        var zone = ResolveTimezone(timezone);
        if (zone == null) errors["timezone"] = "Неизвестный часовой пояс.";
        if (errors.Count != 0) throw FoundationException.Validation("Проверьте параметры статистики.", errors);

        var now = DateTimeOffset.UtcNow;
        var days = period == "7d" ? 7 : period == "30d" ? 30 : 90;
        var from = period == "all" ? (DateTimeOffset?)null : now.AddDays(-days);
        var cutoff = from ?? DateTimeOffset.MinValue;
        var objects = foundation.ReadObjects().Where(x => x.HomeDid == did).ToArray();

        var researchObjects = LatestObjects(objects, ObjectTypes.Research)
            .Where(x => x.CreatedAt >= cutoff && x.CreatedAt <= now).ToArray();
        var materialObjects = LatestObjects(objects, ObjectTypes.Material)
            .Where(x => x.CreatedAt >= cutoff && x.CreatedAt <= now).ToArray();
        var runObjects = LatestObjects(objects, ObjectTypes.Run)
            .Where(x => x.CreatedAt >= cutoff && x.CreatedAt <= now).ToArray();
        var reportObjects = LatestObjects(objects, ObjectTypes.Report)
            .Where(x => x.CreatedAt >= cutoff && x.CreatedAt <= now).ToArray();

        var activity = BuildActivity(now, zone!, days);
        long studyBytes = 0;
        foreach (var item in researchObjects)
        {
            var bytes = Encoding.UTF8.GetByteCount(item.Content.GetRawText());
            studyBytes += bytes;
            AddDay(activity, item.CreatedAt, zone!, day => { day.Studies++; day.RecordBytes += bytes; });
        }

        long fileBytes = 0;
        foreach (var item in materialObjects)
        {
            var bytes = MaterialBytes(item);
            fileBytes += bytes;
            AddDay(activity, item.CreatedAt, zone!, day => { day.Files++; day.FileBytes += bytes; });
        }

        var succeeded = 0;
        var failed = 0;
        var failures = new List<StatsError>();
        foreach (var item in runObjects)
        {
            RunContent? run;
            try { run = item.Content.Deserialize<RunContent>(FoundationJson.Options); }
            catch (JsonException) { continue; }
            if (run == null) continue;
            if (run.State == RunStates.Succeeded)
            {
                succeeded++;
                AddDay(activity, run.StartedAt, zone!, day => day.RunsSucceeded++);
            }
            else if (run.State == RunStates.Failed)
            {
                failed++;
                AddDay(activity, run.StartedAt, zone!, day => day.RunsFailed++);
                failures.Add(new StatsError(
                    item.Key.Id.ToString("D"),
                    "run",
                    string.IsNullOrWhiteSpace(run.ResearchTitle) ? "Запуск исследования завершился ошибкой" : run.ResearchTitle,
                    run.CompletedAt ?? run.StartedAt,
                    "run_failed",
                    run.Research.Id.ToString("D"),
                    item.Key.Id.ToString("D"),
                    null));
            }
        }

        foreach (var item in reportObjects)
            AddDay(activity, item.CreatedAt, zone!, day => day.Reports++);

        return new PersonalStats(
            new StatsPeriod(period!, from, now, timezone!),
            now,
            new StatsStudies(researchObjects.Length, studyBytes),
            new StatsFiles(materialObjects.Length, fileBytes),
            new StatsRuns(succeeded + failed, succeeded, failed),
            new StatsReports(reportObjects.Length),
            new StatsLlm(0, 0, 0, null),
            activity.Values.Select(x => x.ToRecord()).ToArray(),
            failures.OrderByDescending(x => x.OccurredAt).ThenBy(x => x.Id, StringComparer.Ordinal).ToArray());
    }

    private AccountRagConfig DefaultRagConfig() => new(
        1, rag.Enabled, "semantic", 6, 0, 450, 54, "bge-m3", "qwen3:4b", "local", null, "block", DateTimeOffset.UtcNow);

    private void Save(AccountRagConfig config) =>
        settings.Save(new StoredAccountSetting(RagConfigKey, config.Version,
            JsonSerializer.Serialize(config, Json), config.UpdatedAt));

    private static Dictionary<string, string> Validate(RagConfigUpdate input, out AccountMoneyLimit? limit)
    {
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        limit = null;
        if (input.Enabled == null) errors["enabled"] = "Укажите признак включения RAG.";
        if (input.SearchMode is not ("fulltext" or "semantic")) errors["searchMode"] = "Выберите полнотекстовый или смысловой поиск.";
        if (input.TopK is null or < 1 or > 50) errors["topK"] = "Число фрагментов должно быть от 1 до 50.";
        if (input.Threshold is null || double.IsNaN(input.Threshold.Value) || double.IsInfinity(input.Threshold.Value)
            || input.Threshold < 0 || input.Threshold > 1)
            errors["threshold"] = "Порог должен быть от 0 до 1.";
        if (input.ChunkSize is null or < 64 or > 8192) errors["chunkSize"] = "Размер фрагмента должен быть от 64 до 8192.";
        if (input.ChunkOverlap is null or < 0 or > 4096) errors["chunkOverlap"] = "Перекрытие должно быть от 0 до 4096.";
        else if (input.ChunkSize != null && input.ChunkOverlap >= input.ChunkSize)
            errors["chunkOverlap"] = "Перекрытие должно быть меньше размера фрагмента.";
        if (BadModel(input.EmbeddingModel)) errors["embeddingModel"] = "Укажите модель индексации до 128 символов.";
        if (BadModel(input.GenerationModel)) errors["generationModel"] = "Укажите модель генерации до 128 символов.";
        if (BadModel(input.Provider)) errors["provider"] = "Выберите поставщика или укажите локальную модель.";
        if (input.MonthlyLimit != null)
        {
            var amount = input.MonthlyLimit.Amount;
            var currency = input.MonthlyLimit.Currency?.Trim().ToUpperInvariant() ?? "";
            if (amount is null || amount < 0 || !System.Text.RegularExpressions.Regex.IsMatch(currency, "^[A-Z]{3}$"))
                errors["monthlyLimit"] = "Укажите сумму не меньше нуля и код валюты из трёх заглавных латинских букв.";
            else limit = new AccountMoneyLimit(amount.Value, currency);
        }
        if (input.OnLimit is not ("block" or "degrade")) errors["onLimit"] = "Выберите поведение при достижении лимита.";
        return errors;
    }

    private static bool BadModel(string? value) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > 128;

    private static List<string> ChangedFields(AccountRagConfig old, AccountRagConfig next)
    {
        var changed = new List<string>();
        if (old.Enabled != next.Enabled) changed.Add("enabled");
        if (old.SearchMode != next.SearchMode) changed.Add("searchMode");
        if (old.TopK != next.TopK) changed.Add("topK");
        if (Math.Abs(old.Threshold - next.Threshold) > 1e-12) changed.Add("threshold");
        if (old.ChunkSize != next.ChunkSize) changed.Add("chunkSize");
        if (old.ChunkOverlap != next.ChunkOverlap) changed.Add("chunkOverlap");
        if (old.EmbeddingModel != next.EmbeddingModel) changed.Add("embeddingModel");
        if (old.GenerationModel != next.GenerationModel) changed.Add("generationModel");
        if (old.Provider != next.Provider) changed.Add("provider");
        if (!SameLimit(old.MonthlyLimit, next.MonthlyLimit)) changed.Add("monthlyLimit");
        if (old.OnLimit != next.OnLimit) changed.Add("onLimit");
        return RagFieldOrder.Where(changed.Contains).ToList();
    }

    private static bool SameLimit(AccountMoneyLimit? left, AccountMoneyLimit? right) =>
        left == null ? right == null : right != null && left.Amount == right.Amount && left.Currency == right.Currency;

    private static IEnumerable<InformationObjectVersion> LatestObjects(IEnumerable<InformationObjectVersion> objects, string type) =>
        objects.Where(x => x.Type == type)
            .GroupBy(x => x.Key.Id)
            .Select(g => g.OrderByDescending(x => x.Key.Version).First());

    private long MaterialBytes(InformationObjectVersion item)
    {
        MaterialContent? material;
        try { material = item.Content.Deserialize<MaterialContent>(FoundationJson.Options); }
        catch (JsonException) { material = null; }
        if (material == null) return Encoding.UTF8.GetByteCount(item.Content.GetRawText());
        if (!string.IsNullOrWhiteSpace(material.Sha256))
        {
            var original = documents.Read(material.Sha256.Replace("sha256:", "", StringComparison.OrdinalIgnoreCase));
            if (original != null) return original.LongLength;
        }
        if (!string.IsNullOrEmpty(material.Text)) return Encoding.UTF8.GetByteCount(material.Text);
        if (material.GeoJson is { } geo) return Encoding.UTF8.GetByteCount(geo.GetRawText());
        return Encoding.UTF8.GetByteCount(material.Title);
    }

    private static TimeZoneInfo? ResolveTimezone(string? timezone)
    {
        if (string.IsNullOrWhiteSpace(timezone) || timezone.Length > 64) return null;
        try { return TimeZoneInfo.FindSystemTimeZoneById(timezone); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timezone, out var windows) && windows != null)
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById(windows); }
                catch (Exception inner) when (inner is TimeZoneNotFoundException or InvalidTimeZoneException) { }
            }
            return null;
        }
    }

    private static Dictionary<string, ActivityBucket> BuildActivity(DateTimeOffset now, TimeZoneInfo zone, int days)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var result = new Dictionary<string, ActivityBucket>(StringComparer.Ordinal);
        for (var offset = days - 1; offset >= 0; offset--)
        {
            var date = today.AddDays(-offset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            result[date] = new ActivityBucket(date);
        }
        return result;
    }

    private static void AddDay(Dictionary<string, ActivityBucket> activity, DateTimeOffset timestamp,
        TimeZoneInfo zone, Action<ActivityBucket> change)
    {
        var key = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timestamp, zone).DateTime)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (activity.TryGetValue(key, out var bucket)) change(bucket);
    }

    private sealed class ActivityBucket(string date)
    {
        public string Date { get; } = date;
        public int Studies { get; set; }
        public long RecordBytes { get; set; }
        public int Files { get; set; }
        public long FileBytes { get; set; }
        public int RunsSucceeded { get; set; }
        public int RunsFailed { get; set; }
        public int Reports { get; set; }
        public StatsActivityDay ToRecord() => new(Date, Studies, RecordBytes, Files, FileBytes,
            RunsSucceeded, RunsFailed, Reports, 0, 0, 0);
    }
}

using System.Collections.Immutable;
using System.Text.Json;

namespace GeoContext;

public sealed partial class FoundationService
{
    private ObjectView ToView(InformationObjectVersion version, FoundationAccess access)
    {
        var verifiedSignatures = version.Signatures.Select(s =>
            s with { Verified = signatures.Verify(version.PayloadHash, s) }).ToImmutableArray();
        var editor = version.Signatures.LastOrDefault(s => s.Role == SignatureRoles.Editor)?.SignerDid;
        ReportSummary? summary = null;
        if (version.Type == ObjectTypes.Report)
            try
            {
                summary = Summarize(FoundationContent.Parse<ReportContent>(version.Content));
            }
            catch (Exception) { summary = null; }
        return new ObjectView(version.Key, version.Type, "signed", version.HomeDid, version.Content.Clone(),
            ToPolicyView(version.Policy), access.RightsFor(version), version.Authors, editor, verifiedSignatures,
            version.CreatedAt, version.UpdatedAt, version.Previous, version.DerivedFrom, version.Links,
            Etag(version), summary) { KnownAt = version.KnownAt };
    }

    private DraftView ToDraftView(DraftObject draft, FoundationAccess access) => new(draft.Id, draft.Type, "draft",
        draft.CreatorDid, draft.Content.Clone(), ToPolicyView(draft.Policy), access.RightsFor(draft), draft.CreatedAt,
        draft.UpdatedAt, draft.DerivedFrom, DraftEtag(draft));

    private ReportSummary Summarize(ReportContent report)
    {
        var counts = ReportStatuses.All.ToDictionary(x => x, _ => 0, StringComparer.Ordinal);
        foreach (var answer in report.Answers)
            if (counts.ContainsKey(answer.Status)) counts[answer.Status]++;
        var answered = counts[ReportStatuses.Answered] + counts[ReportStatuses.Partial];
        var average = report.Answers.Length == 0 ? 0 : report.Answers.Average(a => a.Confidence);
        return new ReportSummary(report.Answers.Length, answered, Math.Round(average, 4),
            report.Answers.Sum(a => a.Evidence.Length), counts);
    }

    // ---------------- Чтение объектов и отчётов ----------------

    /// <summary>Читает точную версию любого информационного объекта по правам агента.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="key">Адрес версии.</param>
    /// <returns>Представление версии.</returns>
    public ObjectView GetObject(string did, Address key)
    {
        var access = Access(did);
        var version = store.Find(key) ?? throw FoundationException.NotFound();
        if (!IsObjectVisible(access, version)) throw FoundationException.NotFound();
        return ToView(version, access);
    }

    /// <summary>Читает точную версию заданного вида.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="type">Вид объекта.</param>
    /// <param name="key">Адрес версии.</param>
    /// <returns>Представление версии.</returns>
    public ObjectView GetTyped(string did, string type, Address key)
    {
        var access = Access(did);
        var version = access.Require(key, type);
        if (type == ObjectTypes.Report && !CanViewReport(access, version)) throw FoundationException.NotFound();
        return ToView(version, access);
    }

    /// <summary>Читает отчёт со сводкой и проверкой доступа к исследованию и доказательствам.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="key">Адрес версии отчёта.</param>
    /// <returns>Отчёт и сводка.</returns>
    public ReportResponse GetReport(string did, Address key)
    {
        var access = Access(did);
        var version = store.Find(key) ?? throw FoundationException.NotFound();
        if (version.Type != ObjectTypes.Report || !CanViewReport(access, version))
            throw FoundationException.NotFound();
        var report = FoundationContent.Parse<ReportContent>(version.Content);
        return new ReportResponse(ToView(version, access), Summarize(report));
    }

    private bool IsObjectVisible(FoundationAccess access, InformationObjectVersion version) =>
        version.Type == ObjectTypes.Report ? CanViewReport(access, version) : access.CanView(version);

    private bool CanViewReport(FoundationAccess access, InformationObjectVersion reportVersion)
    {
        if (reportVersion.Type != ObjectTypes.Report || !access.CanView(reportVersion)) return false;
        try
        {
            var report = FoundationContent.Parse<ReportContent>(reportVersion.Content);
            var research = store.Find(report.Research);
            if (research == null || research.Type != ObjectTypes.Research || !access.CanView(research)) return false;
            var run = store.Find(report.Run);
            if (run == null || run.Type != ObjectTypes.Run || !access.CanView(run)) return false;
            foreach (var answer in report.Answers)
            {
                var question = store.Find(answer.Question);
                if (question == null || question.Type != ObjectTypes.Question || !access.CanView(question)) return false;
                foreach (var evidence in answer.Evidence)
                {
                    var material = store.Find(evidence.Material);
                    if (material == null || material.Type != ObjectTypes.Material || !access.CanView(material))
                        return false;
                }
            }
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // ---------------- Политики по умолчанию и контрагенты ----------------

    private static string? EncodeCursor(int offset)
    {
        if (offset <= 0) return null;
        var raw = JsonSerializer.SerializeToUtf8Bytes(new { o = offset });
        return Convert.ToBase64String(raw).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    private static int DecodeCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) return 0;
        try
        {
            var raw = cursor.Replace('-', '+').Replace('_', '/');
            var bytes = Convert.FromBase64String(raw.PadRight((raw.Length + 3) / 4 * 4, '='));
            using var doc = JsonDocument.Parse(bytes);
            var offset = doc.RootElement.GetProperty("o").GetInt32();
            if (offset < 0) throw new FormatException();
            return offset;
        }
        catch (Exception)
        {
            throw FoundationException.BadRequest("Некорректный курсор.");
        }
    }

    private static int Limit(int limit) => limit <= 0 ? DefaultLimit : Math.Min(limit, MaxLimit);

    private static Page<T> PageOf<T>(IEnumerable<T> source, string? cursor, int limit)
    {
        var offset = DecodeCursor(cursor);
        var take = Limit(limit);
        var items = source.ToList();
        var page = items.Skip(offset).Take(take).ToList();
        var next = offset + page.Count < items.Count ? EncodeCursor(offset + page.Count) : null;
        return new Page<T>(page, next);
    }

    /// <summary>Список связей контрагентов.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="includeRevoked">Включать разорванные связи.</param>
    /// <param name="cursor">Курсор.</param>
    /// <param name="limit">Лимит.</param>
    /// <returns>Страница связей.</returns>
    public Page<CounterpartyView> ListCounterparties(string did, bool includeRevoked = false, string? cursor = null,
        int limit = DefaultLimit)
    {
        EnsureSeed(did);
        var links = store.ReadLinks()
            .Where(l => (l.AgentA == did || l.AgentB == did) && (includeRevoked || l.Active))
            .Select(l => new CounterpartyView(l.Other(did)!, l.Active ? "active" : "revoked", l.CreatedAt, l.UpdatedAt))
            .OrderBy(x => x.Did, StringComparer.Ordinal);
        return PageOf(links, cursor, limit);
    }

    /// <summary>Устанавливает или восстанавливает симметричную связь с контрагентом.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="otherDid">DID контрагента.</param>
    /// <returns>Связь.</returns>
    public CounterpartyView AddCounterparty(string did, string otherDid)
    {
        otherDid = otherDid?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(otherDid) || otherDid == did || otherDid.Length > 300 ||
            !otherDid.StartsWith("did:", StringComparison.Ordinal))
            throw FoundationException.Validation("Некорректный DID контрагента.");
        var (a, b) = string.CompareOrdinal(did, otherDid) <= 0 ? (did, otherDid) : (otherDid, did);
        var existing = store.ReadLinks().FirstOrDefault(l => l.AgentA == a && l.AgentB == b);
        var now = DateTimeOffset.UtcNow;
        var link = existing == null
            ? new CounterpartyLink(a, b, true, now, now)
            : existing with { Active = true, UpdatedAt = now };
        store.SaveLink(link);
        return new CounterpartyView(link.Other(did)!, "active", link.CreatedAt, link.UpdatedAt);
    }

    /// <summary>Разрывает связь с контрагентом; уже использованные версии сохраняют доступ через ссылки.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="otherDid">DID контрагента.</param>
    /// <returns>Разорванная связь.</returns>
    public CounterpartyView RevokeCounterparty(string did, string otherDid)
    {
        var existing = store.ReadLinks().FirstOrDefault(l => l.Active && l.Other(did) == otherDid) ??
                       throw FoundationException.NotFound();
        var now = DateTimeOffset.UtcNow;
        var link = existing with { Active = false, UpdatedAt = now };
        store.SaveLink(link);
        return new CounterpartyView(link.Other(did)!, "revoked", link.CreatedAt, link.UpdatedAt);
    }

    // ---------------- Выборки, поиск и окружение ----------------

    private IEnumerable<InformationObjectVersion> LatestVisible(FoundationAccess access, bool own, bool environment)
    {
        var latest = store.ReadObjects()
            .GroupBy(v => v.Key.Id)
            .Select(VersionHistory.Latest);
        foreach (var version in latest)
        {
            if (environment && (access.IsOwn(version) || !access.CanUse(version))) continue;
            if (!environment && !IsObjectVisible(access, version)) continue;
            if (own && !access.IsOwn(version)) continue;
            yield return version;
        }
    }

    private static bool MatchesQuery(InformationObjectVersion version, string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        return version.Content.GetRawText().Contains(query.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Список доступных последних версий исследований.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="query">Поисковая строка.</param>
    /// <param name="scope">accessible, own или counterparties.</param>
    /// <param name="cursor">Курсор.</param>
    /// <param name="limit">Лимит.</param>
    /// <param name="ensureSeed">Создавать синтетический набор при первом чтении.</param>
    /// <returns>Страница исследований.</returns>
    public Page<ObjectView> ListResearch(string did, string? query = null, string scope = "accessible",
        string? cursor = null, int limit = DefaultLimit, bool ensureSeed = true)
    {
        if (ensureSeed) EnsureSeed(did);
        var access = Access(did);
        var own = scope == "own";
        if (scope is not ("accessible" or "own" or "counterparties"))
            throw FoundationException.BadRequest("Некорректная область выборки.");
        var items = LatestVisible(access, own, false)
            .Where(v => v.Type == ObjectTypes.Research && MatchesQuery(v, query))
            .Where(v => scope != "counterparties" || !access.IsOwn(v))
            .OrderByDescending(v => v.UpdatedAt).ThenBy(v => v.Key.Id);
        var page = PageOf(items, cursor, limit);
        return new Page<ObjectView>(page.Items.Select(v => ToView(v, access)).ToList(), page.NextCursor);
    }

    /// <summary>Список видимых шаблонов.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="query">Поисковая строка.</param>
    /// <param name="scope">own, environment или all.</param>
    /// <param name="cursor">Курсор.</param>
    /// <param name="limit">Лимит.</param>
    /// <param name="ensureSeed">Создавать синтетический набор при первом чтении.</param>
    /// <returns>Страница шаблонов.</returns>
    public Page<ObjectView> ListTemplates(string did, string? query = null, string scope = "own",
        string? cursor = null, int limit = DefaultLimit, bool ensureSeed = true)
    {
        if (ensureSeed) EnsureSeed(did);
        var access = Access(did);
        if (scope is not ("own" or "environment" or "all"))
            throw FoundationException.BadRequest("Некорректная область выборки.");
        var items = LatestVisible(access, scope == "own", false)
            .Where(v => v.Type == ObjectTypes.Template && MatchesQuery(v, query))
            .Where(v => scope != "environment" || !access.IsOwn(v))
            .OrderByDescending(v => v.UpdatedAt).ThenBy(v => v.Key.Id);
        var page = PageOf(items, cursor, limit);
        return new Page<ObjectView>(page.Items.Select(v => ToView(v, access)).ToList(), page.NextCursor);
    }

    /// <summary>Список доступных последних версий утверждений.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="query">Поисковая строка по содержимому утверждения.</param>
    /// <param name="scope">accessible, own или counterparties.</param>
    /// <param name="cursor">Курсор.</param>
    /// <param name="limit">Лимит.</param>
    /// <param name="ensureSeed">Создавать синтетический набор при первом чтении.</param>
    /// <returns>Страница утверждений.</returns>
    public Page<ObjectView> ListStatements(string did, string? query = null, string scope = "accessible",
        string? cursor = null, int limit = DefaultLimit, bool ensureSeed = true)
    {
        if (ensureSeed) EnsureSeed(did);
        var access = Access(did);
        if (scope is not ("accessible" or "own" or "counterparties"))
            throw FoundationException.BadRequest("Некорректная область выборки.");
        var items = LatestVisible(access, scope == "own", false)
            .Where(v => v.Type == ObjectTypes.Statement && MatchesQuery(v, query))
            .Where(v => scope != "counterparties" || !access.IsOwn(v))
            .OrderByDescending(v => v.UpdatedAt).ThenBy(v => v.Key.Id);
        var page = PageOf(items, cursor, limit);
        return new Page<ObjectView>(page.Items.Select(v => ToView(v, access)).ToList(), page.NextCursor);
    }

    /// <summary>Поиск по доступным объектам своих и связанных контрагентов.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="query">Строка поиска по содержимому.</param>
    /// <param name="type">Фильтр вида или null.</param>
    /// <param name="scope">accessible, own или counterparties.</param>
    /// <param name="cursor">Курсор.</param>
    /// <param name="limit">Лимит.</param>
    /// <param name="ensureSeed">Создавать синтетический набор при первом чтении.</param>
    /// <returns>Страница объектов.</returns>
    public Page<ObjectView> Search(string did, string? query, string? type = null, string scope = "accessible",
        string? cursor = null, int limit = DefaultLimit, bool ensureSeed = true)
    {
        if (ensureSeed) EnsureSeed(did);
        var access = Access(did);
        if (scope is not ("accessible" or "own" or "counterparties"))
            throw FoundationException.BadRequest("Некорректная область выборки.");
        var items = LatestVisible(access, scope == "own", false)
            .Where(v => type == null || v.Type == type)
            .Where(v => scope != "counterparties" || !access.IsOwn(v))
            .Where(v => MatchesQuery(v, query))
            .OrderByDescending(v => v.UpdatedAt).ThenBy(v => v.Key.Id);
        var page = PageOf(items, cursor, limit);
        return new Page<ObjectView>(page.Items.Select(v => ToView(v, access)).ToList(), page.NextCursor);
    }

    /// <summary>Окружение: объекты контрагентов, которые разрешено видеть и использовать.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="query">Поисковая строка.</param>
    /// <param name="type">Фильтр вида.</param>
    /// <param name="counterpartyDid">Фильтр контрагента.</param>
    /// <param name="cursor">Курсор.</param>
    /// <param name="limit">Лимит.</param>
    /// <param name="ensureSeed">Создавать синтетический набор при первом чтении.</param>
    /// <returns>Страница окружения.</returns>
    public Page<EnvironmentItem> Environment(string did, string? query = null, string? type = null,
        string? counterpartyDid = null, string? cursor = null, int limit = DefaultLimit, bool ensureSeed = true)
    {
        if (ensureSeed) EnsureSeed(did);
        var access = Access(did);
        var links = store.ReadLinks().Where(l => l.Active && (l.AgentA == did || l.AgentB == did))
            .Select(l => l.Other(did)!).Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        if (counterpartyDid != null && !links.Contains(counterpartyDid)) return new Page<EnvironmentItem>([], null);
        var latest = store.ReadObjects().GroupBy(v => v.Key.Id)
            .Select(VersionHistory.Latest);
        var items = latest
            .Where(v => !access.IsOwn(v) && links.Contains(v.HomeDid))
            .Where(v => counterpartyDid == null || v.HomeDid == counterpartyDid)
            .Where(v => type == null || v.Type == type)
            .Where(v => access.CanView(v) && access.CanUse(v) && IsObjectVisible(access, v))
            .Where(v => MatchesQuery(v, query))
            .OrderBy(v => v.HomeDid, StringComparer.Ordinal).ThenByDescending(v => v.UpdatedAt).ThenBy(v => v.Key.Id)
            .Select(v => new EnvironmentItem(v.HomeDid, ToView(v, access)));
        return PageOf(items, cursor, limit);
    }
}

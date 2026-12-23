using System.Collections.Immutable;
using System.Text.Json;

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
public sealed class FoundationService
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

    private static Dictionary<string, bool> DefaultPermissions() => new(StringComparer.Ordinal)
    {
        [Rights.View] = true,
        [Rights.Use] = true,
        [Rights.Derive] = false,
        [Rights.Supplement] = false
    };

    private static string Etag(InformationObjectVersion version) => "\"" + version.PayloadHash + "\"";

    private string DraftEtag(DraftObject draft)
    {
        var element = JsonSerializer.SerializeToElement(new
        {
            draft.Id, draft.Type, draft.CreatorDid, draft.Content, draft.Policy, draft.DerivedFrom
        }, FoundationJson.Options);
        return "\"dr-" + CanonicalJson.Hash(CanonicalJson.Encode(element))[..32] + "\"";
    }

    private static string DefaultEtag(Dictionary<string, bool> permissions, int version)
    {
        var element = JsonSerializer.SerializeToElement(new
        {
            permissions = permissions.OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => new[] { x.Key, x.Value ? "1" : "0" }).ToArray(),
            version
        }, FoundationJson.Options);
        return "\"dp-" + CanonicalJson.Hash(CanonicalJson.Encode(element))[..32] + "\"";
    }

    /// <summary>Политика по умолчанию для будущих объектов агента.</summary>
    /// <param name="did">DID агента.</param>
    /// <returns>Представление настройки.</returns>
    public DefaultPolicyView GetDefaultPolicy(string did)
    {
        var record = store.GetDefaultPolicy(did);
        if (record == null)
        {
            var defaults = DefaultPermissions();
            return new DefaultPolicyView(defaults, 0, DateTimeOffset.UnixEpoch,
                DefaultEtag(defaults, 0));
        }
        return new DefaultPolicyView(new Dictionary<string, bool>(record.Permissions, StringComparer.Ordinal),
            record.Version, record.UpdatedAt, DefaultEtag(record.Permissions, record.Version));
    }

    /// <summary>Меняет политику по умолчанию только для будущих объектов текущего агента.</summary>
    /// <param name="did">DID агента.</param>
    /// <param name="input">Новая матрица прав.</param>
    /// <param name="ifMatch">ETag текущей настройки.</param>
    /// <returns>Новая настройка.</returns>
    public DefaultPolicyView SetDefaultPolicy(string did, DefaultPolicyInput input, string? ifMatch)
    {
        var current = GetDefaultPolicy(did);
        if (string.IsNullOrWhiteSpace(ifMatch))
            throw FoundationException.BadRequest("Требуется заголовок If-Match с ETag политики.");
        if (!string.Equals(ifMatch.Trim(), current.Etag, StringComparison.Ordinal))
            throw FoundationException.Conflict("Настройка политики устарела.", "version_conflict");
        var permissions = PolicyDocument.Normalize(input.Permissions);
        var next = new AgentPolicyDefault(did, permissions, current.Version + 1, DateTimeOffset.UtcNow);
        store.SaveDefaultPolicy(next);
        return new DefaultPolicyView(new Dictionary<string, bool>(permissions, StringComparer.Ordinal), next.Version,
            next.UpdatedAt, DefaultEtag(permissions, next.Version));
    }

    private PolicyDocument ResolvePolicyForNew(string agentDid, PolicySpec? spec, PolicyDocument? inherited,
        Address? inheritFrom, string inheritedKind, DateTimeOffset? fixedAt)
    {
        if (spec?.Permissions != null)
            return PolicyDocument.Create(spec.Permissions, agentDid,
                new PolicyOrigin("author_explicit", inheritFrom), fixedAt);
        if (inherited != null)
            return PolicyDocument.Create(inherited.Permissions, inherited.AuthorDid,
                new PolicyOrigin(inheritedKind, inheritFrom), fixedAt);
        var record = store.GetDefaultPolicy(agentDid);
        var permissions = record?.Permissions ?? DefaultPermissions();
        return PolicyDocument.Create(permissions, agentDid, new PolicyOrigin("author_default"), fixedAt);
    }

    private PolicyDocument FixedPolicy(PolicyDocument policy, DateTimeOffset at) =>
        policy with
        {
            Permissions = new Dictionary<string, bool>(policy.Permissions, StringComparer.Ordinal),
            Fixed = true,
            FixedAt = policy.FixedAt ?? at
        };

    private static PolicyView ToPolicyView(PolicyDocument policy) => new(
        policy.Id, policy.Version,
        new Dictionary<string, bool>(policy.Permissions, StringComparer.Ordinal),
        policy.AuthorDid,
        new PolicyOriginView(policy.Origin.Kind, policy.Origin.From),
        policy.Fixed, policy.FixedAt);

    private static ImmutableArray<AuthorRecord> InheritAuthors(ImmutableArray<AuthorRecord> authors, Address source)
    {
        if (authors.IsDefaultOrEmpty) return [];
        return [.. authors.Select(a => a with { Origin = "inherited", From = source, FirstVersion = 1 })];
    }

    private InformationObjectVersion MakeSignedVersion(Address key, string type, string homeDid, JsonElement content,
        PolicyDocument policy, ImmutableArray<AuthorRecord> baseAuthors, Address? previous, Address? derivedFrom,
        ImmutableArray<Address> links, string signerDid, string signatureRole, DateTimeOffset now)
    {
        var fixedPolicy = policy.Fixed ? policy : FixedPolicy(policy, now);
        var authors = baseAuthors.IsDefault ? ImmutableArray<AuthorRecord>.Empty : baseAuthors;
        if (signatureRole is SignatureRoles.Author or SignatureRoles.Coauthor)
        {
            if (authors.IsDefaultOrEmpty) authors = [];
            if (!authors.Any(a => a.Did == signerDid))
                authors = [.. authors, new AuthorRecord(signerDid, signatureRole, now, key.Version, "signature")];
        }
        var placeholder = new InformationObjectVersion(key, type, homeDid, content.Clone(), fixedPolicy, authors,
            [], now, now, previous, derivedFrom, links, "");
        var hash = ObjectPayload.Hash(placeholder);
        var signature = signatures.Sign(signerDid, hash, signatureRole, now);
        if (!signatures.Verify(hash, signature))
            throw new InvalidOperationException("Сервис подписи сформировал недействительную подпись.");
        return placeholder with { PayloadHash = hash, Signatures = [signature] };
    }

    private InformationObjectVersion MakeNextVersion(InformationObjectVersion previous, JsonElement content,
        ImmutableArray<Address> links, string signerDid, string signatureRole, DateTimeOffset now)
    {
        var nextKey = previous.Key with { Version = previous.Key.Version + 1 };
        if (store.Find(nextKey) != null)
            throw FoundationException.Conflict("Версия объекта уже существует.", "version_conflict");
        return MakeSignedVersion(nextKey, previous.Type, previous.HomeDid, content, previous.Policy, previous.Authors,
            previous.Key, previous.DerivedFrom, links, signerDid, signatureRole, now);
    }

    private static void CheckIfMatch(InformationObjectVersion version, string? ifMatch)
    {
        if (string.IsNullOrWhiteSpace(ifMatch))
            throw FoundationException.BadRequest("Требуется заголовок If-Match с ETag текущей версии.");
        if (!string.Equals(ifMatch.Trim(), Etag(version), StringComparison.Ordinal))
            throw FoundationException.Conflict("Версия объекта устарела.", "version_conflict");
    }

    private void CheckDraftIfMatch(DraftObject draft, string? ifMatch)
    {
        if (string.IsNullOrWhiteSpace(ifMatch))
            throw FoundationException.BadRequest("Требуется заголовок If-Match с ETag черновика.");
        if (!string.Equals(ifMatch.Trim(), DraftEtag(draft), StringComparison.Ordinal))
            throw FoundationException.Conflict("Черновик изменён другим запросом.", "version_conflict");
    }

    private void ValidateContent(string type, JsonElement content)
    {
        var errors = FoundationContent.Validate(type, content, catalog);
        if (errors.Count == 0) return;
        throw FoundationException.Validation("Нарушены правила содержимого объекта.",
            new Dictionary<string, string> { ["content"] = "invalid_content" });
    }

    private void ValidateContentOrThrow(string type, JsonElement content)
    {
        var errors = FoundationContent.Validate(type, content, catalog);
        if (errors.Count != 0) throw FoundationException.Validation(errors[0]);
    }

    private ImmutableArray<Address> ExtractLinks(string type, JsonElement content)
    {
        IEnumerable<Address> links = type switch
        {
            ObjectTypes.Research => FoundationContent.Parse<ResearchContent>(content).Questions,
            ObjectTypes.Question => QuestionLinks(FoundationContent.Parse<QuestionContent>(content)),
            ObjectTypes.Template => FoundationContent.Parse<TemplateContent>(content).Questions,
            ObjectTypes.Material => [],
            ObjectTypes.Run => RunLinks(FoundationContent.Parse<RunContent>(content)),
            ObjectTypes.Report => ReportLinks(FoundationContent.Parse<ReportContent>(content)),
            ObjectTypes.Statement => StatementLinks(FoundationContent.Parse<StatementContent>(content)),
            _ => []
        };
        return [.. links.Distinct()];
    }

    private static IEnumerable<Address> QuestionLinks(QuestionContent question)
    {
        foreach (var material in question.Materials) yield return material;
        if (question.Statements == null) yield break;
        foreach (var statement in question.Statements)
            yield return new Address(statement.Id, statement.Version);
    }

    private static IEnumerable<Address> RunLinks(RunContent run)
    {
        yield return run.Research;
        foreach (var question in run.Questions)
        {
            yield return question.Question;
            foreach (var material in question.Materials) yield return material.Material;
            if (question.Statements == null) continue;
            foreach (var statement in question.Statements)
                yield return new Address(statement.Id, statement.Version);
        }
        if (run.Report is { } report) yield return report;
    }

    private static IEnumerable<Address> StatementLinks(StatementContent statement)
    {
        foreach (var source in statement.Results)
        {
            yield return new Address(source.Research.Id, source.Research.Version);
            yield return new Address(source.Question.Id, source.Question.Version);
            yield return new Address(source.Run.Id, source.Run.Version);
            yield return new Address(source.Result.Id, source.Result.Version);
            foreach (var evidence in source.Evidence) yield return evidence.Material;
        }
    }

    private static IEnumerable<Address> ReportLinks(ReportContent report)
    {
        yield return report.Run;
        yield return report.Research;
        foreach (var answer in report.Answers)
        {
            yield return answer.Question;
            foreach (var evidence in answer.Evidence) yield return evidence.Material;
        }
    }

    private void ValidateContentReferences(FoundationAccess access, string type, JsonElement content)
    {
        switch (type)
        {
            case ObjectTypes.Research:
                var research = FoundationContent.Parse<ResearchContent>(content);
                if (research.Questions.Select(x => x.Id).Distinct().Count() != research.Questions.Count)
                    throw FoundationException.Validation("Вопрос может входить в исследование только одной версией.");
                foreach (var question in research.Questions)
                    access.RequireUse(access.Require(question, ObjectTypes.Question));
                break;
            case ObjectTypes.Question:
                var questionContent = FoundationContent.Parse<QuestionContent>(content);
                foreach (var material in questionContent.Materials)
                    access.RequireUse(access.Require(material, ObjectTypes.Material));
                if (questionContent.Statements != null)
                    foreach (var statement in questionContent.Statements)
                        access.RequireUse(access.Require(new Address(statement.Id, statement.Version),
                            ObjectTypes.Statement));
                break;
            case ObjectTypes.Template:
                var template = FoundationContent.Parse<TemplateContent>(content);
                if (template.Questions.Select(x => x.Id).Distinct().Count() != template.Questions.Count)
                    throw FoundationException.Validation("Вопрос может входить в шаблон только одной версией.");
                foreach (var question in template.Questions)
                    access.RequireUse(access.Require(question, ObjectTypes.Question));
                break;
            case ObjectTypes.Material:
                break;
            default:
                break;
        }
    }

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
            Etag(version), summary);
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
            .Select(g => g.OrderByDescending(v => v.Key.Version).First());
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
            .OrderByDescending(v => v.UpdatedAt).ThenBy(v => v.Key.Id).ThenByDescending(v => v.Key.Version);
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
            .OrderByDescending(v => v.UpdatedAt).ThenBy(v => v.Key.Id).ThenByDescending(v => v.Key.Version);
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
            .OrderByDescending(v => v.UpdatedAt).ThenBy(v => v.Key.Id).ThenByDescending(v => v.Key.Version);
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
            .Select(g => g.OrderByDescending(v => v.Key.Version).First());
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

    /// <summary>Создаёт и подписывает объект расширяемого вида, зарегистрированного в каталоге.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="input">Вид, содержимое, политика и ссылки.</param>
    /// <returns>Подписанная версия.</returns>
    public ObjectView CreateObject(string did, GenericObjectInput input)
    {
        if (!catalog.IsKnown(input.Type)) throw FoundationException.Validation("Неизвестный вид объекта.");
        if (input.Type is ObjectTypes.Run or ObjectTypes.Report or ObjectTypes.Statement)
            throw FoundationException.Validation("Запуск, отчёт и утверждение создаются только штатными операциями.");
        ValidateContentOrThrow(input.Type, input.Content);
        var access = Access(did);
        ValidateContentReferences(access, input.Type, input.Content);
        var now = DateTimeOffset.UtcNow;
        ImmutableArray<AuthorRecord> inherited = [];
        PolicyDocument policy;
        if (input.DerivedFrom is Address derived)
        {
            var source = access.Require(derived);
            if (source.Type != input.Type)
                throw FoundationException.Validation("Производный объект должен иметь тот же вид, что исходный.");
            access.RequireDerive(source);
            inherited = InheritAuthors(source.Authors, source.Key);
            policy = input.Policy?.Permissions != null
                ? PolicyDocument.Create(input.Policy.Permissions, did, new PolicyOrigin("author_explicit", derived), now)
                : PolicyDocument.Create(source.Policy.Permissions, source.Policy.AuthorDid,
                    new PolicyOrigin("derived", derived), now);
        }
        else if (input.InheritFrom is Address inherit)
        {
            var source = access.Require(inherit);
            policy = input.Policy?.Permissions != null
                ? PolicyDocument.Create(input.Policy.Permissions, did, new PolicyOrigin("author_explicit", inherit), now)
                : PolicyDocument.Create(source.Policy.Permissions, source.Policy.AuthorDid,
                    new PolicyOrigin("inherited", inherit), now);
        }
        else
            policy = ResolvePolicyForNew(did, input.Policy, null, null, "inherited", now);
        var links = ExtractLinks(input.Type, input.Content).ToList();
        if (input.Links != null)
            foreach (var link in input.Links)
            {
                access.Require(link);
                if (!links.Contains(link)) links.Add(link);
            }
        var role = inherited.IsEmpty || inherited.Any(a => a.Did == did)
            ? SignatureRoles.Author : SignatureRoles.Coauthor;
        var key = new Address(Guid.NewGuid(), 1);
        var version = MakeSignedVersion(key, input.Type, did, input.Content.Clone(), policy, inherited, null,
            input.DerivedFrom, [.. links], did, role, now);
        store.Append(version);
        return ToView(version, Access(did));
    }

    // ---------------- Материалы ----------------

    /// <summary>Создаёт подписанный материал от имени текущего агента.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="input">Данные материала.</param>
    /// <returns>Подписанная версия.</returns>
    public ObjectView CreateMaterial(string did, MaterialInput input)
    {
        var now = DateTimeOffset.UtcNow;
        var content = FoundationContent.ToElement(new MaterialContent(input.Kind, input.Title,
            input.MediaType ?? (input.Kind == "geojson" ? "application/geo+json" : "text/plain"),
            input.Text, input.GeoJson, input.Sha256));
        ValidateContentOrThrow(ObjectTypes.Material, content);
        var policy = ResolvePolicyForNew(did, input.Policy, null, null, "inherited", now);
        var key = new Address(Guid.NewGuid(), 1);
        var version = MakeSignedVersion(key, ObjectTypes.Material, did, content, policy, [], null, null, [], did,
            SignatureRoles.Author, now);
        store.Append(version);
        return ToView(version, Access(did));
    }

    /// <summary>Создаёт новую версию материала; политика и авторы сохраняются, подпись фиксирует редактора.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="key">Текущая версия материала.</param>
    /// <param name="input">Изменения.</param>
    /// <param name="ifMatch">ETag текущей версии.</param>
    /// <returns>Новая версия.</returns>
    public ObjectView UpdateMaterial(string did, Address key, UpdateMaterialInput input, string? ifMatch)
    {
        var access = Access(did);
        var current = access.Require(key, ObjectTypes.Material);
        access.RequireSupplement(current);
        CheckIfMatch(current, ifMatch);
        var old = FoundationContent.Parse<MaterialContent>(current.Content);
        var next = new MaterialContent(input.Kind ?? old.Kind, input.Title ?? old.Title, input.MediaType ?? old.MediaType,
            input.Text ?? old.Text, input.ClearGeoJson ? null : input.GeoJson ?? old.GeoJson, input.Sha256 ?? old.Sha256);
        var content = FoundationContent.ToElement(next);
        ValidateContentOrThrow(ObjectTypes.Material, content);
        var version = MakeNextVersion(current, content, [], did, SignatureRoles.Editor, DateTimeOffset.UtcNow);
        store.Append(version);
        return ToView(version, Access(did));
    }

    // ---------------- Утверждения ----------------

    private static StatementContext StatementContextOf(InformationObjectVersion statement, StatementContent content)
    {
        var links = new List<StatementResearchLink>();
        var seen = new HashSet<Guid>();
        foreach (var source in content.Results)
        {
            if (!seen.Add(source.Research.Id)) continue;
            links.Add(new StatementResearchLink(new Address(source.Research.Id, source.Research.Version),
                source.Research.Title));
        }
        return new StatementContext(statement.Key.Id, statement.Key.Version, content.Title, content.Text, links);
    }

    private List<StatementContext> ResolveStatementContexts(FoundationAccess access,
        List<StatementContext>? requested)
    {
        if (requested == null || requested.Count == 0) return [];
        var result = new List<StatementContext>();
        var seen = new HashSet<Guid>();
        foreach (var item in requested)
        {
            if (item == null || item.Id == Guid.Empty || item.Version < 1)
                throw FoundationException.Validation("Некорректная ссылка на утверждение-контекст.");
            if (!seen.Add(item.Id)) continue;
            var statement = access.Require(new Address(item.Id, item.Version), ObjectTypes.Statement);
            access.RequireUse(statement);
            var content = FoundationContent.Parse<StatementContent>(statement.Content);
            result.Add(StatementContextOf(statement, content));
        }
        return result;
    }

    private int RunNumber(Address research, Address runKey)
    {
        var runs = store.ReadObjects()
            .Where(v => v.Type == ObjectTypes.Run)
            .Select(v => (Version: v, Content: FoundationContent.Parse<RunContent>(v.Content)))
            .Where(x => x.Content.Research.Id == research.Id)
            .OrderBy(x => x.Content.StartedAt).ThenBy(x => x.Version.Key.Id)
            .ToList();
        var index = runs.FindIndex(x => x.Version.Key == runKey);
        return index >= 0 ? index + 1 : Math.Max(1, runs.Count);
    }

    private StatementResultSource BuildStatementResultSource(FoundationAccess access, StatementResultInput input)
    {
        if (input == null || input.Result is not Address resultAddress || input.Question is not Address questionAddress ||
            resultAddress.Id == Guid.Empty || resultAddress.Version < 1 || questionAddress.Id == Guid.Empty ||
            questionAddress.Version < 1)
            throw FoundationException.Validation("Не указаны точные ссылки на результат и вопрос утверждения.");
        var reportVersion = store.Find(resultAddress);
        if (reportVersion == null || reportVersion.Type != ObjectTypes.Report || !CanViewReport(access, reportVersion))
            throw FoundationException.NotFound();
        var report = FoundationContent.Parse<ReportContent>(reportVersion.Content);
        if (input.Run != null && input.Run != report.Run)
            throw FoundationException.Validation("Ссылка на запуск не соответствует результату утверждения.");
        if (input.Research != null && input.Research != report.Research)
            throw FoundationException.Validation("Ссылка на исследование не соответствует результату утверждения.");
        var answer = report.Answers.FirstOrDefault(a => a.Question == questionAddress);
        if (answer == null)
            throw FoundationException.Validation("Результат не содержит ответа на указанный вопрос утверждения.");
        var researchVersion = store.Find(report.Research);
        var runVersion = store.Find(report.Run);
        var questionVersion = store.Find(questionAddress);
        if (researchVersion == null || researchVersion.Type != ObjectTypes.Research ||
            runVersion == null || runVersion.Type != ObjectTypes.Run ||
            questionVersion == null || questionVersion.Type != ObjectTypes.Question)
            throw FoundationException.NotFound();
        access.RequireUse(reportVersion);
        access.RequireUse(runVersion);
        access.RequireUse(researchVersion);
        access.RequireUse(questionVersion);
        var researchContent = FoundationContent.Parse<ResearchContent>(researchVersion.Content);
        var runContent = FoundationContent.Parse<RunContent>(runVersion.Content);
        var reportSignature = reportVersion.Signatures.FirstOrDefault(s =>
                                  s.Role is SignatureRoles.Author or SignatureRoles.Coauthor) ??
                              reportVersion.Signatures.FirstOrDefault();
        var runExecutor = new StatementAgentRef(runContent.ExecutorDid);
        var resultExecutor = new StatementAgentRef(report.ExecutorDid);
        var evidenceList = ImmutableArray.CreateBuilder<StatementEvidenceRecord>();
        foreach (var evidence in answer.Evidence)
        {
            var materialVersion = store.Find(evidence.Material);
            if (materialVersion == null || materialVersion.Type != ObjectTypes.Material)
                throw FoundationException.NotFound();
            access.RequireUse(materialVersion);
            var materialContent = FoundationContent.Parse<MaterialContent>(materialVersion.Content);
            var materialSignature = materialVersion.Signatures.FirstOrDefault(s =>
                                        s.Role is SignatureRoles.Author or SignatureRoles.Coauthor) ??
                                    materialVersion.Signatures.First();
            var author = materialVersion.Authors.FirstOrDefault(a => a.Role == SignatureRoles.Author) ??
                         materialVersion.Authors.First();
            evidenceList.Add(new StatementEvidenceRecord(evidence.Fragment, materialVersion.Key,
                materialContent.Title, materialContent.Kind, materialVersion.Authors, author.Did, materialSignature,
                materialVersion.Policy));
        }
        return new StatementResultSource(
            new StatementResearchSource(researchVersion.Key.Id, researchVersion.Key.Version, researchContent.Title,
                researchVersion.Policy),
            new StatementQuestionSource(questionAddress.Id, questionAddress.Version, answer.QuestionText,
                answer.Authors),
            new StatementRunSource(runVersion.Key.Id, runVersion.Key.Version, RunNumber(researchVersion.Key, runVersion.Key),
                runContent.StartedAt, runContent.CompletedAt, runContent.ExecutorDid, runExecutor),
            new StatementResultInfo(reportVersion.Key.Id, reportVersion.Key.Version, reportVersion.CreatedAt,
                report.ExecutorDid, resultExecutor, reportSignature),
            answer.Status, answer.Confidence, answer.ConfidenceExplanation, answer.Answer, evidenceList.ToImmutable())
        {
            Model = answer.Model
        };
    }

    /// <summary>Принимает предложение и подписывает утверждение либо создаёт его новую версию.</summary>
    /// <param name="did">DID агента сеанса.</param>
    /// <param name="input">Заголовок, содержание, ссылки на результаты и, для обновления, предыдущая версия.</param>
    /// <returns>Подписанная версия утверждения.</returns>
    public ObjectView CreateStatement(string did, CreateStatementInput input)
    {
        var access = Access(did);
        var fieldErrors = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(input.Title)) fieldErrors["title"] = "title_required";
        if (string.IsNullOrWhiteSpace(input.Text)) fieldErrors["text"] = "text_required";
        if (input.Results == null || input.Results.Count == 0) fieldErrors["results"] = "results_required";
        if (fieldErrors.Count != 0)
            throw FoundationException.Validation("Нарушены правила утверждения.", fieldErrors);
        var sources = new List<StatementResultSource>();
        var seen = new HashSet<(Guid Result, int ResultVersion, Guid Question, int QuestionVersion)>();
        foreach (var item in input.Results!)
        {
            var source = BuildStatementResultSource(access, item);
            var key = (source.Result.Id, source.Result.Version, source.Question.Id, source.Question.Version);
            if (seen.Add(key)) sources.Add(source);
        }
        var content = FoundationContent.ToElement(new StatementContent(input.Title!.Trim(), input.Text!.Trim(),
            [.. sources]));
        ValidateContentOrThrow(ObjectTypes.Statement, content);
        var now = DateTimeOffset.UtcNow;
        InformationObjectVersion version;
        if (input.BasedOn is Address basedOn)
        {
            var current = access.Require(basedOn, ObjectTypes.Statement);
            access.RequireSupplement(current);
            version = MakeNextVersion(current, content, ExtractLinks(ObjectTypes.Statement, content), did,
                SignatureRoles.Editor, now);
        }
        else
        {
            var policy = ResolvePolicyForNew(did, input.Policy, null, null, "inherited", now);
            var key = new Address(Guid.NewGuid(), 1);
            version = MakeSignedVersion(key, ObjectTypes.Statement, did, content, policy, [], null, null,
                ExtractLinks(ObjectTypes.Statement, content), did, SignatureRoles.Author, now);
        }
        store.Append(version);
        return ToView(version, Access(did));
    }

    // ---------------- Исследование и вопросы ----------------

    /// <summary>Запускает стартовый сценарий: пустое исследование, шаблон или копия.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="input">Параметры старта.</param>
    /// <returns>Созданное исследование и первый вопрос/черновик.</returns>
    public StartResearchResult StartResearch(string did, StartResearchInput input)
    {
        var now = DateTimeOffset.UtcNow;
        var access = Access(did);
        return input.Mode switch
        {
            "empty" => StartEmpty(did, input, now),
            "template" => StartFromTemplate(did, access, input, now),
            "copy" => StartFromCopy(did, access, input, now),
            _ => throw FoundationException.Validation("Режим старта должен быть empty, template или copy.")
        };
    }

    private StartResearchResult StartEmpty(string did, StartResearchInput input, DateTimeOffset now)
    {
        var researchId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var researchKey = new Address(researchId, 1);
        var questionKey = new Address(questionId, 1);
        var researchPolicy = ResolvePolicyForNew(did, input.Policy, null, null, "inherited", now);
        PolicyDocument questionPolicy;
        if (input.QuestionPolicy?.Permissions != null)
            questionPolicy = PolicyDocument.Create(input.QuestionPolicy.Permissions, did,
                new PolicyOrigin("author_explicit", researchKey), now);
        else
            questionPolicy = PolicyDocument.Create(researchPolicy.Permissions, researchPolicy.AuthorDid,
                new PolicyOrigin("inherited", researchKey), now);
        var questionContent = FoundationContent.ToElement(new QuestionContent(input.FirstQuestionText ?? "", [], 0));
        ValidateContentOrThrow(ObjectTypes.Question, questionContent);
        var question = MakeSignedVersion(questionKey, ObjectTypes.Question, did, questionContent, questionPolicy, [],
            null, null, [], did, SignatureRoles.Author, now);
        var researchContent = FoundationContent.ToElement(new ResearchContent(input.Title ?? "", [questionKey],
            input.AdditionalFields));
        ValidateContentOrThrow(ObjectTypes.Research, researchContent);
        var research = MakeSignedVersion(researchKey, ObjectTypes.Research, did, researchContent, researchPolicy, [],
            null, null, [questionKey], did, SignatureRoles.Author, now);
        store.Append(question, research);
        var current = Access(did);
        return new StartResearchResult(ToView(research, current), null, ToView(question, current));
    }

    private (List<InformationObjectVersion> Versions, List<Address> Questions) CloneComposition(FoundationAccess access,
        string did, IEnumerable<Address> sourceQuestions, DateTimeOffset now)
    {
        var versions = new List<InformationObjectVersion>();
        var questionAddresses = new List<Address>();
        var materials = new Dictionary<Address, Address>();
        foreach (var sourceQuestionAddress in sourceQuestions)
        {
            var sourceQuestion = store.Find(sourceQuestionAddress) ??
                                 throw FoundationException.Validation("Ссылка на вопрос недоступна.");
            if (sourceQuestion.Type != ObjectTypes.Question)
                throw FoundationException.Validation("Ссылка не является вопросом.");
            access.RequireDerive(sourceQuestion);
            var sourceContent = FoundationContent.Parse<QuestionContent>(sourceQuestion.Content);
            var newMaterials = new List<Address>();
            foreach (var materialAddress in sourceContent.Materials)
            {
                if (!materials.TryGetValue(materialAddress, out var newMaterialAddress))
                {
                    var sourceMaterial = store.Find(materialAddress) ??
                                         throw FoundationException.Validation("Ссылка на материал недоступна.");
                    if (sourceMaterial.Type != ObjectTypes.Material)
                        throw FoundationException.Validation("Ссылка не является материалом.");
                    access.RequireDerive(sourceMaterial);
                    var materialPolicy = PolicyDocument.Create(sourceMaterial.Policy.Permissions,
                        sourceMaterial.Policy.AuthorDid, new PolicyOrigin("derived", sourceMaterial.Key), now);
                    var inheritedMaterialAuthors = InheritAuthors(sourceMaterial.Authors, sourceMaterial.Key);
                    var materialRole = inheritedMaterialAuthors.IsEmpty || inheritedMaterialAuthors.Any(a => a.Did == did)
                        ? SignatureRoles.Author : SignatureRoles.Coauthor;
                    newMaterialAddress = new Address(Guid.NewGuid(), 1);
                    var newMaterial = MakeSignedVersion(newMaterialAddress, ObjectTypes.Material, did,
                        sourceMaterial.Content.Clone(), materialPolicy, inheritedMaterialAuthors, null,
                        sourceMaterial.Key, [], did, materialRole, now);
                    versions.Add(newMaterial);
                    materials[materialAddress] = newMaterialAddress;
                }
                newMaterials.Add(newMaterialAddress);
            }
            var questionContent = FoundationContent.ToElement(new QuestionContent(sourceContent.Text, newMaterials,
                sourceContent.Position, sourceContent.Statements));
            ValidateContentOrThrow(ObjectTypes.Question, questionContent);
            var questionPolicy = PolicyDocument.Create(sourceQuestion.Policy.Permissions, sourceQuestion.Policy.AuthorDid,
                new PolicyOrigin("derived", sourceQuestion.Key), now);
            var inheritedAuthors = InheritAuthors(sourceQuestion.Authors, sourceQuestion.Key);
            var role = inheritedAuthors.IsEmpty || inheritedAuthors.Any(a => a.Did == did)
                ? SignatureRoles.Author : SignatureRoles.Coauthor;
            var newQuestionAddress = new Address(Guid.NewGuid(), 1);
            var newQuestion = MakeSignedVersion(newQuestionAddress, ObjectTypes.Question, did, questionContent,
                questionPolicy, inheritedAuthors, null, sourceQuestion.Key, [.. newMaterials], did, role, now);
            versions.Add(newQuestion);
            questionAddresses.Add(newQuestionAddress);
        }
        return (versions, questionAddresses);
    }

    private StartResearchResult StartFromTemplate(string did, FoundationAccess access, StartResearchInput input,
        DateTimeOffset now)
    {
        if (input.Template is not Address templateAddress)
            throw FoundationException.Validation("Не указана версия шаблона.");
        if (input.Policy?.Permissions != null)
            throw FoundationException.Validation("Политика производного объекта наследуется от исходного.");
        var template = access.Require(templateAddress, ObjectTypes.Template);
        access.RequireDerive(template);
        var templateContent = FoundationContent.Parse<TemplateContent>(template.Content);
        var (versions, questionAddresses) = CloneComposition(access, did, templateContent.Questions, now);
        var researchPolicy = PolicyDocument.Create(template.Policy.Permissions, template.Policy.AuthorDid,
            new PolicyOrigin("derived", template.Key), now);
        var inherited = InheritAuthors(template.Authors, template.Key);
        var role = inherited.IsEmpty || inherited.Any(a => a.Did == did) ? SignatureRoles.Author : SignatureRoles.Coauthor;
        var researchKey = new Address(Guid.NewGuid(), 1);
        var content = FoundationContent.ToElement(new ResearchContent(input.Title ?? templateContent.Title,
            questionAddresses, input.AdditionalFields));
        ValidateContentOrThrow(ObjectTypes.Research, content);
        var research = MakeSignedVersion(researchKey, ObjectTypes.Research, did, content, researchPolicy, inherited,
            null, template.Key, [.. questionAddresses], did, role, now);
        versions.Add(research);
        store.Append([.. versions]);
        var view = ToView(research, Access(did));
        return new StartResearchResult(view);
    }

    private StartResearchResult StartFromCopy(string did, FoundationAccess access, StartResearchInput input,
        DateTimeOffset now)
    {
        if (input.SourceResearch is not Address sourceAddress)
            throw FoundationException.Validation("Не указана версия исходного исследования.");
        if (input.Policy?.Permissions != null)
            throw FoundationException.Validation("Политика производного объекта наследуется от исходного.");
        var source = access.Require(sourceAddress, ObjectTypes.Research);
        access.RequireDerive(source);
        var sourceContent = FoundationContent.Parse<ResearchContent>(source.Content);
        var (versions, questionAddresses) = CloneComposition(access, did, sourceContent.Questions, now);
        var policy = PolicyDocument.Create(source.Policy.Permissions, source.Policy.AuthorDid,
            new PolicyOrigin("derived", source.Key), now);
        var inherited = InheritAuthors(source.Authors, source.Key);
        var role = inherited.IsEmpty || inherited.Any(a => a.Did == did) ? SignatureRoles.Author : SignatureRoles.Coauthor;
        var researchKey = new Address(Guid.NewGuid(), 1);
        var content = FoundationContent.ToElement(new ResearchContent(input.Title ?? sourceContent.Title,
            questionAddresses, sourceContent.AdditionalFields));
        ValidateContentOrThrow(ObjectTypes.Research, content);
        var research = MakeSignedVersion(researchKey, ObjectTypes.Research, did, content, policy, inherited, null,
            source.Key, [.. questionAddresses], did, role, now);
        versions.Add(research);
        store.Append([.. versions]);
        return new StartResearchResult(ToView(research, Access(did)));
    }

    /// <summary>Создаёт новую версию исследования с изменённым названием, порядком вопросов или полями.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="key">Текущая версия исследования.</param>
    /// <param name="input">Изменения.</param>
    /// <param name="ifMatch">ETag текущей версии.</param>
    /// <returns>Новая версия.</returns>
    public ObjectView UpdateResearch(string did, Address key, UpdateResearchInput input, string? ifMatch)
    {
        var access = Access(did);
        var current = access.Require(key, ObjectTypes.Research);
        access.RequireSupplement(current);
        CheckIfMatch(current, ifMatch);
        var old = FoundationContent.Parse<ResearchContent>(current.Content);
        var questions = input.Questions ?? old.Questions;
        if (questions.Select(x => x.Id).Distinct().Count() != questions.Count)
            throw FoundationException.Validation("Вопрос может входить в исследование только одной версией.");
        var oldSet = old.Questions.ToHashSet();
        foreach (var questionAddress in questions)
        {
            var question = store.Find(questionAddress);
            if (question == null || question.Type != ObjectTypes.Question) throw FoundationException.NotFound();
            if (oldSet.Contains(questionAddress)) access.RequireView(question);
            else access.RequireUse(question);
        }
        var additional = input.ClearAdditionalFields ? null : input.AdditionalFields ?? old.AdditionalFields;
        var content = FoundationContent.ToElement(new ResearchContent(input.Title ?? old.Title, questions, additional));
        ValidateContentOrThrow(ObjectTypes.Research, content);
        var version = MakeNextVersion(current, content, [.. questions.Distinct()], did, SignatureRoles.Editor,
            DateTimeOffset.UtcNow);
        store.Append(version);
        return ToView(version, Access(did));
    }

    /// <summary>Создаёт новый вопрос от имени текущего агента и добавляет его в исследование.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="researchKey">Текущая версия исследования.</param>
    /// <param name="input">Текст, материалы и политика вопроса.</param>
    /// <param name="ifMatch">ETag исследования.</param>
    /// <returns>Новая версия исследования и созданный вопрос.</returns>
    public QuestionMutationResult AddQuestionToResearch(string did, Address researchKey, AddQuestionInput input,
        string? ifMatch)
    {
        var access = Access(did);
        var research = access.Require(researchKey, ObjectTypes.Research);
        access.RequireSupplement(research);
        CheckIfMatch(research, ifMatch);
        var researchContent = FoundationContent.Parse<ResearchContent>(research.Content);
        var now = DateTimeOffset.UtcNow;
        var materials = input.Materials ?? [];
        foreach (var material in materials) access.RequireUse(access.Require(material, ObjectTypes.Material));
        var statements = ResolveStatementContexts(access, input.Statements);
        var questionPolicy = input.Policy?.Permissions != null
            ? PolicyDocument.Create(input.Policy.Permissions, did, new PolicyOrigin("author_explicit", research.Key), now)
            : PolicyDocument.Create(research.Policy.Permissions, research.Policy.AuthorDid,
                new PolicyOrigin("inherited", research.Key), now);
        var questionKey = new Address(Guid.NewGuid(), 1);
        var questionContent = FoundationContent.ToElement(new QuestionContent(input.Text, [.. materials],
            researchContent.Questions.Count, statements));
        ValidateContentOrThrow(ObjectTypes.Question, questionContent);
        var questionLinks = materials.Concat(statements.Select(s => new Address(s.Id, s.Version))).ToImmutableArray();
        var question = MakeSignedVersion(questionKey, ObjectTypes.Question, did, questionContent, questionPolicy, [],
            null, null, questionLinks, did, SignatureRoles.Author, now);
        var newQuestions = new List<Address>(researchContent.Questions) { questionKey };
        var newContent = FoundationContent.ToElement(new ResearchContent(researchContent.Title, newQuestions,
            researchContent.AdditionalFields));
        ValidateContentOrThrow(ObjectTypes.Research, newContent);
        var nextResearch = MakeNextVersion(research, newContent, [.. newQuestions], did, SignatureRoles.Editor, now);
        store.Append(question, nextResearch);
        var current = Access(did);
        return new QuestionMutationResult(ToView(nextResearch, current), ToView(question, current));
    }

    /// <summary>Добавляет существующую версию вопроса в исследование по ссылке.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="researchKey">Текущая версия исследования.</param>
    /// <param name="input">Ссылка на вопрос.</param>
    /// <param name="ifMatch">ETag исследования.</param>
    /// <returns>Новая версия исследования.</returns>
    public ObjectView LinkQuestionToResearch(string did, Address researchKey, LinkQuestionInput input,
        string? ifMatch)
    {
        var access = Access(did);
        var research = access.Require(researchKey, ObjectTypes.Research);
        access.RequireSupplement(research);
        CheckIfMatch(research, ifMatch);
        var question = access.Require(input.Question, ObjectTypes.Question);
        access.RequireUse(question);
        var content = FoundationContent.Parse<ResearchContent>(research.Content);
        if (content.Questions.Any(x => x.Id == input.Question.Id))
            throw FoundationException.Validation("Вопрос уже входит в исследование.");
        var questions = new List<Address>(content.Questions) { input.Question };
        var nextContent = FoundationContent.ToElement(new ResearchContent(content.Title, questions,
            content.AdditionalFields));
        ValidateContentOrThrow(ObjectTypes.Research, nextContent);
        var next = MakeNextVersion(research, nextContent, [.. questions], did, SignatureRoles.Editor,
            DateTimeOffset.UtcNow);
        store.Append(next);
        return ToView(next, Access(did));
    }

    /// <summary>Создаёт явную подпись соавтора на новой версии объекта без изменения содержания.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="key">Текущая версия объекта.</param>
    /// <param name="ifMatch">ETag текущей версии.</param>
    /// <returns>Новая версия с подписью соавтора.</returns>
    public ObjectView CoauthorObject(string did, Address key, string? ifMatch)
    {
        var access = Access(did);
        var current = access.Require(key);
        if (current.Type is not (ObjectTypes.Research or ObjectTypes.Question or ObjectTypes.Material or
            ObjectTypes.Statement))
            throw FoundationException.Forbidden("Для этого вида объекта соавторство не поддерживается.");
        access.RequireSupplement(current);
        CheckIfMatch(current, ifMatch);
        var version = MakeNextVersion(current, current.Content.Clone(), current.Links, did, SignatureRoles.Coauthor,
            DateTimeOffset.UtcNow);
        store.Append(version);
        return ToView(version, Access(did));
    }

    /// <summary>Изменяет текст вопроса и/или утверждения-контексты; политика и материалы сохраняются.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="key">Текущая версия вопроса.</param>
    /// <param name="input">Новый текст и/или список утверждений-контекстов.</param>
    /// <param name="ifMatch">ETag текущей версии.</param>
    /// <returns>Новая версия вопроса.</returns>
    public ObjectView UpdateQuestion(string did, Address key, UpdateQuestionInput input, string? ifMatch)
    {
        var access = Access(did);
        var current = access.Require(key, ObjectTypes.Question);
        access.RequireSupplement(current);
        CheckIfMatch(current, ifMatch);
        var old = FoundationContent.Parse<QuestionContent>(current.Content);
        var statements = input.Statements != null
            ? ResolveStatementContexts(access, input.Statements)
            : old.Statements;
        var content = FoundationContent.ToElement(new QuestionContent(input.Text ?? old.Text, old.Materials,
            old.Position, statements));
        ValidateContentOrThrow(ObjectTypes.Question, content);
        var links = old.Materials.Concat((statements ?? []).Select(s => new Address(s.Id, s.Version))).ToImmutableArray();
        var version = MakeNextVersion(current, content, links, did, SignatureRoles.Editor,
            DateTimeOffset.UtcNow);
        store.Append(version);
        return ToView(version, Access(did));
    }

    /// <summary>Привязывает точную версию материала к вопросу.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="questionKey">Текущая версия вопроса.</param>
    /// <param name="input">Ссылка на материал.</param>
    /// <param name="ifMatch">ETag вопроса.</param>
    /// <returns>Новая версия вопроса.</returns>
    public ObjectView AttachMaterial(string did, Address questionKey, AttachMaterialInput input, string? ifMatch)
    {
        var access = Access(did);
        var question = access.Require(questionKey, ObjectTypes.Question);
        access.RequireSupplement(question);
        CheckIfMatch(question, ifMatch);
        var material = access.Require(input.Material, ObjectTypes.Material);
        access.RequireUse(material);
        var content = FoundationContent.Parse<QuestionContent>(question.Content);
        if (content.Materials.Any(x => x.Id == input.Material.Id))
            throw FoundationException.Validation("Материал уже привязан к вопросу; используйте явное обновление версии.");
        var materials = new List<Address>(content.Materials) { input.Material };
        var nextContent = FoundationContent.ToElement(new QuestionContent(content.Text, materials, content.Position,
            content.Statements));
        ValidateContentOrThrow(ObjectTypes.Question, nextContent);
        var next = MakeNextVersion(question, nextContent,
            ExtractLinks(ObjectTypes.Question, nextContent), did, SignatureRoles.Editor, DateTimeOffset.UtcNow);
        store.Append(next);
        return ToView(next, Access(did));
    }

    /// <summary>Явно переводит привязку вопроса на новую версию того же материала.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="questionKey">Текущая версия вопроса.</param>
    /// <param name="materialId">Идентификатор привязанного материала.</param>
    /// <param name="input">Новая версия материала.</param>
    /// <param name="ifMatch">ETag вопроса.</param>
    /// <returns>Новая версия вопроса.</returns>
    public ObjectView ReplaceMaterialBinding(string did, Address questionKey, Guid materialId,
        AttachMaterialInput input, string? ifMatch)
    {
        if (input.Material.Id != materialId)
            throw FoundationException.Validation("Новая версия должна относиться к тому же материалу.");
        var access = Access(did);
        var question = access.Require(questionKey, ObjectTypes.Question);
        access.RequireSupplement(question);
        CheckIfMatch(question, ifMatch);
        var material = access.Require(input.Material, ObjectTypes.Material);
        access.RequireUse(material);
        var content = FoundationContent.Parse<QuestionContent>(question.Content);
        var index = content.Materials.FindIndex(x => x.Id == materialId);
        if (index < 0) throw FoundationException.NotFound();
        var materials = new List<Address>(content.Materials);
        materials[index] = input.Material;
        var nextContent = FoundationContent.ToElement(new QuestionContent(content.Text, materials, content.Position,
            content.Statements));
        ValidateContentOrThrow(ObjectTypes.Question, nextContent);
        var next = MakeNextVersion(question, nextContent,
            ExtractLinks(ObjectTypes.Question, nextContent), did, SignatureRoles.Editor, DateTimeOffset.UtcNow);
        store.Append(next);
        return ToView(next, Access(did));
    }

    /// <summary>Отвязывает материал от вопроса новой версией.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="questionKey">Текущая версия вопроса.</param>
    /// <param name="materialId">Идентификатор материала.</param>
    /// <param name="ifMatch">ETag вопроса.</param>
    /// <returns>Новая версия вопроса.</returns>
    public ObjectView DetachMaterial(string did, Address questionKey, Guid materialId, string? ifMatch)
    {
        var access = Access(did);
        var question = access.Require(questionKey, ObjectTypes.Question);
        access.RequireSupplement(question);
        CheckIfMatch(question, ifMatch);
        var content = FoundationContent.Parse<QuestionContent>(question.Content);
        if (!content.Materials.Any(x => x.Id == materialId)) throw FoundationException.NotFound();
        var materials = content.Materials.Where(x => x.Id != materialId).ToList();
        var nextContent = FoundationContent.ToElement(new QuestionContent(content.Text, materials, content.Position,
            content.Statements));
        ValidateContentOrThrow(ObjectTypes.Question, nextContent);
        var next = MakeNextVersion(question, nextContent,
            ExtractLinks(ObjectTypes.Question, nextContent), did, SignatureRoles.Editor, DateTimeOffset.UtcNow);
        store.Append(next);
        return ToView(next, Access(did));
    }

    /// <summary>Создаёт производный вопрос с наследованием авторов и политики исходного.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="sourceKey">Исходная версия вопроса.</param>
    /// <param name="input">Необязательный новый текст.</param>
    /// <returns>Подписанный производный вопрос.</returns>
    public ObjectView DeriveQuestion(string did, Address sourceKey, DeriveQuestionInput input)
    {
        var access = Access(did);
        var source = access.Require(sourceKey, ObjectTypes.Question);
        access.RequireDerive(source);
        var sourceContent = FoundationContent.Parse<QuestionContent>(source.Content);
        foreach (var material in sourceContent.Materials)
            access.RequireUse(access.Require(material, ObjectTypes.Material));
        var now = DateTimeOffset.UtcNow;
        var content = FoundationContent.ToElement(new QuestionContent(input.Text ?? sourceContent.Text,
            sourceContent.Materials, sourceContent.Position, sourceContent.Statements));
        ValidateContentOrThrow(ObjectTypes.Question, content);
        var policy = PolicyDocument.Create(source.Policy.Permissions, source.Policy.AuthorDid,
            new PolicyOrigin("derived", source.Key), now);
        var inherited = InheritAuthors(source.Authors, source.Key);
        var role = inherited.IsEmpty || inherited.Any(a => a.Did == did) ? SignatureRoles.Author : SignatureRoles.Coauthor;
        var key = new Address(Guid.NewGuid(), 1);
        var question = MakeSignedVersion(key, ObjectTypes.Question, did, content, policy, inherited, null, source.Key,
            ExtractLinks(ObjectTypes.Question, content), did, role, now);
        store.Append(question);
        return ToView(question, Access(did));
    }

    /// <summary>Сохраняет собственный шаблон из версии исследования без запусков и отчётов.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="researchKey">Версия исследования.</param>
    /// <param name="input">Название-заготовка.</param>
    /// <returns>Подписанный шаблон.</returns>
    public ObjectView CreateTemplateFromResearch(string did, Address researchKey, CreateTemplateInput input)
    {
        var access = Access(did);
        var research = access.Require(researchKey, ObjectTypes.Research);
        access.RequireDerive(research);
        var content = FoundationContent.Parse<ResearchContent>(research.Content);
        var now = DateTimeOffset.UtcNow;
        var (versions, questionAddresses) = CloneComposition(access, did, content.Questions, now);
        var policy = PolicyDocument.Create(research.Policy.Permissions, research.Policy.AuthorDid,
            new PolicyOrigin("derived", research.Key), now);
        var inherited = InheritAuthors(research.Authors, research.Key);
        var role = inherited.IsEmpty || inherited.Any(a => a.Did == did) ? SignatureRoles.Author : SignatureRoles.Coauthor;
        var key = new Address(Guid.NewGuid(), 1);
        var templateContent = FoundationContent.ToElement(new TemplateContent(input.Title ?? content.Title,
            questionAddresses));
        ValidateContentOrThrow(ObjectTypes.Template, templateContent);
        var template = MakeSignedVersion(key, ObjectTypes.Template, did, templateContent, policy, inherited, null,
            research.Key, [.. questionAddresses], did, role, now);
        versions.Add(template);
        store.Append([.. versions]);
        return ToView(template, Access(did));
    }

    // ---------------- Черновики и первая подпись ----------------

    /// <summary>Создаёт черновик объекта до первой подписи с редактируемой политикой.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="input">Данные черновика.</param>
    /// <returns>Черновик.</returns>
    public DraftView CreateDraft(string did, DraftInput input)
    {
        if (input.Type is not (ObjectTypes.Research or ObjectTypes.Question or ObjectTypes.Material or ObjectTypes.Template))
            throw FoundationException.Validation("Черновики поддерживаются для исследования, вопроса, материала и шаблона.");
        if (!catalog.IsKnown(input.Type)) throw FoundationException.Validation("Неизвестный вид объекта.");
        ValidateContent(input.Type, input.Content);
        var access = Access(did);
        PolicyDocument policy;
        if (input.DerivedFrom is Address derived)
        {
            var source = access.Require(derived);
            if (source.Type != input.Type)
                throw FoundationException.Validation("Производный черновик должен иметь тот же вид, что исходный объект.");
            access.RequireDerive(source);
        }
        if (input.Policy?.Permissions != null)
            policy = PolicyDocument.Create(input.Policy.Permissions, did,
                new PolicyOrigin("author_explicit", input.InheritFrom ?? input.DerivedFrom), null);
        else if (input.InheritFrom is Address inherit)
            policy = PolicyDocument.Create(access.Require(inherit).Policy.Permissions,
                access.Require(inherit).Policy.AuthorDid, new PolicyOrigin("inherited", inherit), null);
        else if (input.DerivedFrom is Address derivedFrom)
        {
            var source = access.Require(derivedFrom);
            policy = PolicyDocument.Create(source.Policy.Permissions, source.Policy.AuthorDid,
                new PolicyOrigin("derived", derivedFrom), null);
        }
        else
        {
            var defaults = store.GetDefaultPolicy(did)?.Permissions ?? DefaultPermissions();
            policy = PolicyDocument.Create(defaults, did, new PolicyOrigin("author_default"), null);
        }
        var now = DateTimeOffset.UtcNow;
        var draft = new DraftObject(Guid.NewGuid(), input.Type, did, input.Content.Clone(), policy, now, now,
            input.DerivedFrom);
        store.SaveDraft(draft);
        return ToDraftView(draft, access);
    }

    /// <summary>Читает собственный черновик.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="id">Идентификатор черновика.</param>
    /// <returns>Черновик.</returns>
    public DraftView GetDraft(string did, Guid id)
    {
        var draft = store.FindDraft(id);
        if (draft == null || draft.CreatorDid != did) throw FoundationException.NotFound();
        return ToDraftView(draft, Access(did));
    }

    /// <summary>Меняет содержимое или политику черновика до подписи.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="id">Идентификатор черновика.</param>
    /// <param name="input">Изменения.</param>
    /// <param name="ifMatch">ETag черновика.</param>
    /// <returns>Изменённый черновик.</returns>
    public DraftView UpdateDraft(string did, Guid id, UpdateDraftInput input, string? ifMatch)
    {
        var draft = store.FindDraft(id);
        if (draft == null || draft.CreatorDid != did) throw FoundationException.NotFound();
        CheckDraftIfMatch(draft, ifMatch);
        var content = input.Content ?? draft.Content;
        ValidateContent(draft.Type, content);
        var policy = draft.Policy;
        if (input.Policy?.Permissions != null)
            policy = PolicyDocument.Create(input.Policy.Permissions, did,
                new PolicyOrigin("author_explicit", draft.Policy.Origin.From), null);
        var next = draft with
        {
            Content = content.Clone(), Policy = policy, UpdatedAt = DateTimeOffset.UtcNow
        };
        store.SaveDraft(next);
        return ToDraftView(next, Access(did));
    }

    /// <summary>Подписывает черновик первой версией как автор и фиксирует политику.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="id">Идентификатор черновика.</param>
    /// <returns>Подписанная версия.</returns>
    public ObjectView SignDraft(string did, Guid id)
    {
        var draft = store.FindDraft(id);
        if (draft == null || draft.CreatorDid != did) throw FoundationException.NotFound();
        ValidateContentOrThrow(draft.Type, draft.Content);
        var access = Access(did);
        ValidateContentReferences(access, draft.Type, draft.Content);
        var now = DateTimeOffset.UtcNow;
        var inherited = ImmutableArray<AuthorRecord>.Empty;
        if (draft.DerivedFrom is Address derived)
        {
            var source = access.Require(derived);
            inherited = InheritAuthors(source.Authors, source.Key);
        }
        var role = inherited.IsEmpty || inherited.Any(a => a.Did == did) ? SignatureRoles.Author : SignatureRoles.Coauthor;
        var key = new Address(draft.Id, 1);
        if (store.Find(key) != null) throw FoundationException.Conflict("Версия уже существует.");
        var policy = FixedPolicy(draft.Policy, now);
        var links = ExtractLinks(draft.Type, draft.Content);
        var version = MakeSignedVersion(key, draft.Type, did, draft.Content.Clone(), policy, inherited, null,
            draft.DerivedFrom, links, did, role, now);
        store.Append(version);
        store.DeleteDraft(draft.Id);
        return ToView(version, Access(did));
    }

    /// <summary>Удаляет неопубликованный черновик.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="id">Идентификатор черновика.</param>
    /// <param name="ifMatch">ETag черновика.</param>
    public void DeleteDraft(string did, Guid id, string? ifMatch)
    {
        var draft = store.FindDraft(id);
        if (draft == null || draft.CreatorDid != did) throw FoundationException.NotFound();
        CheckDraftIfMatch(draft, ifMatch);
        store.DeleteDraft(id);
    }

    // ---------------- Запуск, отчёт и расхождение ----------------

    /// <summary>Запускает исследование текущим агентом, фиксирует снимок и создаёт подписанный отчёт.</summary>
    /// <param name="did">DID агента-исполнителя.</param>
    /// <param name="researchKey">Точная версия исследования.</param>
    /// <param name="ct">Токен отмены.</param>
    /// <returns>Запуск и отчёт либо сбой запуска.</returns>
    public RunOutcome RunResearch(string did, Address researchKey, CancellationToken ct = default) =>
        RunResearchAsync(did, researchKey, ct).GetAwaiter().GetResult();

    /// <summary>Асинхронно запускает исследование и сохраняет подписанный отчёт с обменом с моделью.</summary>
    /// <param name="did">DID агента-исполнителя.</param>
    /// <param name="researchKey">Точная версия исследования.</param>
    /// <param name="ct">Токен отмены.</param>
    /// <returns>Запуск и отчёт либо сбой запуска.</returns>
    public async Task<RunOutcome> RunResearchAsync(string did, Address researchKey, CancellationToken ct = default)
    {
        var access = Access(did);
        var research = access.Require(researchKey, ObjectTypes.Research);
        access.RequireUse(research);
        var researchContent = FoundationContent.Parse<ResearchContent>(research.Content);
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(researchContent.Title)) errors["title"] = "title_required";
        if (researchContent.Questions.Count == 0) errors["questions"] = "question_required";
        var questionVersions = new List<(InformationObjectVersion Version, QuestionContent Content)>();
        for (var i = 0; i < researchContent.Questions.Count; i++)
        {
            var questionAddress = researchContent.Questions[i];
            var question = store.Find(questionAddress);
            if (question == null || question.Type != ObjectTypes.Question)
            {
                errors[$"questions[{i}]"] = "question_unavailable";
                continue;
            }
            if (!access.CanView(question)) throw FoundationException.NotFound();
            access.RequireUse(question);
            var questionContent = FoundationContent.Parse<QuestionContent>(question.Content);
            if (string.IsNullOrWhiteSpace(questionContent.Text))
                errors[$"questions[{i}].text"] = "question_text_required";
            if (questionContent.Materials.Count == 0 &&
                (questionContent.Statements == null || questionContent.Statements.Count == 0))
                errors[$"questions[{i}].materials"] = "material_required";
            questionVersions.Add((question, questionContent));
        }
        if (errors.Count != 0)
            throw FoundationException.Validation("Исследование не готово к запуску.", errors);

        var now = DateTimeOffset.UtcNow;
        var snapshots = new List<(RunQuestionSnapshot Snapshot, List<(InformationObjectVersion Version, MaterialContent Content)> Materials)>();
        var runnerQuestions = new List<RunnerQuestion>();
        for (var i = 0; i < questionVersions.Count; i++)
        {
            var (question, questionContent) = questionVersions[i];
            var materialSnapshots = new List<RunMaterialSnapshot>();
            var materialVersions = new List<(InformationObjectVersion Version, MaterialContent Content)>();
            var runnerMaterials = new List<RunnerMaterial>();
            foreach (var materialAddress in questionContent.Materials)
            {
                var material = store.Find(materialAddress);
                if (material == null || material.Type != ObjectTypes.Material)
                    throw FoundationException.Validation("Материал вопроса недоступен для запуска.");
                if (!access.CanView(material)) throw FoundationException.NotFound();
                access.RequireUse(material);
                var materialContent = FoundationContent.Parse<MaterialContent>(material.Content);
                materialSnapshots.Add(new RunMaterialSnapshot(material.Key, materialContent.Title, materialContent.Kind,
                    material.Authors, material.Policy, material.PayloadHash));
                materialVersions.Add((material, materialContent));
                runnerMaterials.Add(new RunnerMaterial(material.Key, materialContent.Title, materialContent.Kind,
                    materialContent.Text, materialContent.GeoJson));
            }
            var snapshot = new RunQuestionSnapshot(question.Key, i, questionContent.Text, question.Authors,
                question.Policy, [.. materialSnapshots], questionContent.Statements);
            snapshots.Add((snapshot, materialVersions));
            var runnerStatements = (questionContent.Statements ?? [])
                .Select(s => new RunnerStatement(new Address(s.Id, s.Version), s.Title, s.Text))
                .ToImmutableArray();
            runnerQuestions.Add(new RunnerQuestion(question.Key, questionContent.Text, [.. runnerMaterials],
                runnerStatements));
        }

        var runId = Guid.NewGuid();
        var reportId = Guid.NewGuid();
        var runAddress = new Address(runId, 1);
        var reportAddress = new Address(reportId, 1);
        var policy = PolicyDocument.Create(research.Policy.Permissions, research.Policy.AuthorDid,
            new PolicyOrigin("inherited", research.Key), now);
        var runAuthors = ImmutableArray<AuthorRecord>.Empty;
        var reportAuthors = ImmutableArray<AuthorRecord>.Empty;
        RunnerResult? result = null;
        string? failure = null;
        try
        {
            result = await runner.ExecuteAsync(runnerQuestions, did, ct);
            if (!ValidateRunnerResult(result, snapshots))
            {
                failure = "Исполнитель вернул некорректный результат.";
                result = null;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (RagClientException e)
        {
            failure = e.Message;
        }
        catch (Exception)
        {
            failure = "Исполнитель запуска завершился с ошибкой.";
        }

        var completed = DateTimeOffset.UtcNow;
        if (failure != null || result == null)
        {
            var runContentElement = FoundationContent.ToElement(new RunContent(research.Key, researchContent.Title,
                research.Authors, research.Policy, [.. snapshots.Select(x => x.Snapshot)], did, RunStates.Failed,
                now, completed, failure ?? "Запуск не выполнен.", null));
            ValidateContentOrThrow(ObjectTypes.Run, runContentElement);
            var run = MakeSignedVersion(runAddress, ObjectTypes.Run, did, runContentElement, policy, runAuthors, null,
                null, ExtractLinks(ObjectTypes.Run, runContentElement), did, SignatureRoles.Author, now);
            store.Append(run);
            return new RunOutcome(ToView(run, Access(did)), null);
        }

        var answers = ImmutableArray.CreateBuilder<ReportQuestionAnswer>();
        var materialLookup = snapshots.SelectMany(x => x.Materials)
            .GroupBy(x => x.Version.Key).ToDictionary(g => g.Key, g => g.First().Version);
        for (var i = 0; i < snapshots.Count; i++)
        {
            var (snapshot, materials) = snapshots[i];
            var answer = result.Answers[i];
            var evidence = ImmutableArray.CreateBuilder<EvidenceRecord>();
            var allowedMaterials = materials.Select(m => m.Version.Key).ToHashSet();
            foreach (var item in answer.Evidence)
            {
                if (!allowedMaterials.Contains(item.Material)) continue;
                var materialVersion = materialLookup[item.Material];
                var materialContent = FoundationContent.Parse<MaterialContent>(materialVersion.Content);
                var signature = materialVersion.Signatures.FirstOrDefault(s =>
                                    s.Role is SignatureRoles.Author or SignatureRoles.Coauthor) ??
                                materialVersion.Signatures.First();
                if (!signatures.Verify(materialVersion.PayloadHash, signature))
                    throw FoundationException.Validation("Подпись материала недействительна.");
                var primaryAuthor = materialVersion.Authors.FirstOrDefault(a => a.Role == SignatureRoles.Author) ??
                                    materialVersion.Authors.First();
                evidence.Add(new EvidenceRecord(item.Fragment, materialVersion.Key, materialContent.Title,
                    materialContent.Kind, primaryAuthor.Did, materialVersion.Authors, signature));
            }
            answers.Add(new ReportQuestionAnswer(snapshot.Question, snapshot.Position, snapshot.Text, snapshot.Authors,
                answer.Status, answer.Confidence, answer.ConfidenceExplanation, answer.Answer, evidence.ToImmutable())
            {
                Model = answer.Model
            });
        }
        var runContent = new RunContent(research.Key, researchContent.Title, research.Authors, research.Policy,
            [.. snapshots.Select(x => x.Snapshot)], did, RunStates.Succeeded, now, completed, null, reportAddress);
        var runElement = FoundationContent.ToElement(runContent);
        ValidateContentOrThrow(ObjectTypes.Run, runElement);
        var reportContent = new ReportContent(runAddress, research.Key, researchContent.Title, did,
            answers.ToImmutable());
        var reportElement = FoundationContent.ToElement(reportContent);
        ValidateContentOrThrow(ObjectTypes.Report, reportElement);
        var runLinks = ExtractLinks(ObjectTypes.Run, runElement);
        var reportLinks = ExtractLinks(ObjectTypes.Report, reportElement);
        var runVersion = MakeSignedVersion(runAddress, ObjectTypes.Run, did, runElement, policy, runAuthors, null,
            null, runLinks, did, SignatureRoles.Author, now);
        var reportVersion = MakeSignedVersion(reportAddress, ObjectTypes.Report, did, reportElement, policy,
            reportAuthors, null, null, reportLinks, did, SignatureRoles.Author, now);
        store.Append(runVersion, reportVersion);
        var view = Access(did);
        return new RunOutcome(ToView(runVersion, view), ToView(reportVersion, view));
    }

    private static bool ValidateRunnerResult(RunnerResult result,
        List<(RunQuestionSnapshot Snapshot, List<(InformationObjectVersion Version, MaterialContent Content)> Materials)> snapshots)
    {
        if (result.Answers.IsDefault || result.Answers.Length != snapshots.Count) return false;
        for (var i = 0; i < snapshots.Count; i++)
        {
            var answer = result.Answers[i];
            if (!ReportStatuses.IsValid(answer.Status) || double.IsNaN(answer.Confidence) ||
                double.IsInfinity(answer.Confidence) || answer.Confidence < 0 || answer.Confidence > 1 ||
                string.IsNullOrWhiteSpace(answer.ConfidenceExplanation) || answer.Answer == null ||
                answer.Status is ReportStatuses.Answered or ReportStatuses.Partial &&
                string.IsNullOrWhiteSpace(answer.Answer)) return false;
            if (answer.Evidence.IsDefault) return false;
        }
        return true;
    }

    /// <summary>История запусков исследования от новых к старым.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="researchId">Идентификатор исследования.</param>
    /// <param name="cursor">Курсор.</param>
    /// <param name="limit">Лимит.</param>
    /// <returns>Страница истории.</returns>
    public Page<RunHistoryItem> ListRuns(string did, Guid researchId, string? cursor = null, int limit = DefaultLimit)
    {
        var access = Access(did);
        var researchVersions = store.FindById(researchId).Where(v => v.Type == ObjectTypes.Research).ToArray();
        if (researchVersions.Length == 0 || !researchVersions.Any(access.CanView))
            throw FoundationException.NotFound();
        var runs = store.ReadObjects().Where(v => v.Type == ObjectTypes.Run)
            .Select(v => (Version: v, Content: FoundationContent.Parse<RunContent>(v.Content)))
            .Where(x => x.Content.Research.Id == researchId && access.CanView(x.Version))
            .OrderByDescending(x => x.Content.StartedAt).ThenBy(x => x.Version.Key.Id)
            .Select(x => ToRunHistory(x.Version, x.Content, access));
        return PageOf(runs, cursor, limit);
    }

    private RunHistoryItem ToRunHistory(InformationObjectVersion run, RunContent content, FoundationAccess access)
    {
        Address? report = null;
        if (content.Report is Address reportAddress)
        {
            var reportVersion = store.Find(reportAddress);
            if (reportVersion != null && CanViewReport(access, reportVersion)) report = reportAddress;
        }
        return new RunHistoryItem(run.Key, content.State, content.StartedAt, content.CompletedAt, content.Research,
            content.ExecutorDid, report, content.Failure);
    }

    /// <summary>Вычисляет расхождение текущей версии исследования с последним видимым запуском.</summary>
    /// <param name="did">DID сеанса.</param>
    /// <param name="researchId">Идентификатор исследования.</param>
    /// <returns>Сравнение.</returns>
    public DivergenceView GetDivergence(string did, Guid researchId)
    {
        var access = Access(did);
        var researchVersions = store.FindById(researchId).Where(v => v.Type == ObjectTypes.Research)
            .OrderByDescending(v => v.Key.Version).ToArray();
        var current = researchVersions.FirstOrDefault(access.CanView) ?? throw FoundationException.NotFound();
        var currentContent = FoundationContent.Parse<ResearchContent>(current.Content);
        var runs = store.ReadObjects().Where(v => v.Type == ObjectTypes.Run)
            .Select(v => (Version: v, Content: FoundationContent.Parse<RunContent>(v.Content)))
            .Where(x => x.Content.Research.Id == researchId && access.CanView(x.Version))
            .OrderByDescending(x => x.Content.StartedAt).ThenByDescending(x => x.Version.Key.Version)
            .ToList();
        if (runs.Count == 0)
            return new DivergenceView(false, current.Key, null, false, []);
        var last = runs[0];
        var changes = new List<DivergenceChange>();
        if (current.Key != last.Version.Key && last.Content.Research != current.Key)
        {
            if (currentContent.Title != last.Content.ResearchTitle)
                changes.Add(new DivergenceChange("title_changed", "Название исследования изменено после запуска."));
            var currentQuestions = currentContent.Questions;
            var runQuestions = last.Content.Questions;
            if (!currentQuestions.SequenceEqual(runQuestions.Select(q => q.Question)))
                changes.Add(new DivergenceChange("questions_changed", "Состав или порядок вопросов изменены после запуска."));
            var currentSet = currentQuestions.ToHashSet();
            var runSet = runQuestions.Select(q => q.Question).ToHashSet();
            foreach (var added in currentQuestions.Where(q => !runSet.Contains(q)))
                changes.Add(new DivergenceChange("question_added", "Добавлен или изменён вопрос.", added));
            foreach (var removed in runQuestions.Where(q => !currentSet.Contains(q.Question)))
                changes.Add(new DivergenceChange("question_removed", "Вопрос удалён или заменён версией.", removed.Question));
            foreach (var snapshot in runQuestions)
            {
                if (!currentSet.Contains(snapshot.Question)) continue;
                var questionVersion = store.Find(snapshot.Question);
                if (questionVersion == null) continue;
                var questionContent = FoundationContent.Parse<QuestionContent>(questionVersion.Content);
                if (!questionContent.Materials.SequenceEqual(snapshot.Materials.Select(m => m.Material)))
                    changes.Add(new DivergenceChange("question_materials_changed",
                        "Набор или версии материалов вопроса изменены.", snapshot.Question));
                if (!SameAuthors(questionVersion.Authors, snapshot.Authors))
                    changes.Add(new DivergenceChange("question_authors_changed",
                        "Авторы вопроса изменены.", snapshot.Question));
                if (!SamePolicy(questionVersion.Policy, snapshot.Policy))
                    changes.Add(new DivergenceChange("question_policy_changed",
                        "Политика вопроса изменена.", snapshot.Question));
            }
            if (!SamePolicy(current.Policy, last.Content.ResearchPolicy))
                changes.Add(new DivergenceChange("research_policy_changed", "Политика исследования изменена."));
            if (!SameAuthors(current.Authors, last.Content.ResearchAuthors))
                changes.Add(new DivergenceChange("research_authors_changed", "Авторы исследования изменены."));
            if (changes.Count == 0)
                changes.Add(new DivergenceChange("research_version_changed",
                    "Версия исследования изменена после запуска."));
        }
        return new DivergenceView(true, current.Key, ToRunHistory(last.Version, last.Content, access),
            changes.Count > 0, changes);
    }

    private static bool SameAuthors(ImmutableArray<AuthorRecord> left, ImmutableArray<AuthorRecord> right) =>
        left.Select(a => (a.Did, a.Role)).SequenceEqual(right.Select(a => (a.Did, a.Role)));

    private static bool SamePolicy(PolicyDocument left, PolicyDocument right) =>
        left.SameImmutableAs(right);

    /// <summary>Создаёт набор данных для demonstration/тестов через сервис.</summary>
    /// <param name="did">DID агента.</param>
    /// <returns>Сводка.</returns>
    public SeedResult EnsureSyntheticData(string did) =>
        syntheticSeeder?.Ensure(did) ?? throw FoundationException.Validation("Синтетический набор не настроен.");
}

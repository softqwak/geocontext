using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using Xunit;

namespace GeoContext;

internal sealed class MemoryFoundationStore : IFoundationStore
{
    private readonly List<InformationObjectVersion> objects = [];
    private readonly Dictionary<Guid, DraftObject> drafts = new();
    private readonly Dictionary<(string A, string B), CounterpartyLink> links = new();
    private readonly Dictionary<string, AgentPolicyDefault> defaults = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> metadata = new(StringComparer.Ordinal);
    private readonly Dictionary<(string, string, string), IdempotencyRecord> idempotency = new();

    public InformationObjectVersion[] ReadObjects() => objects.ToArray();
    public InformationObjectVersion? Find(Address key) => objects.FirstOrDefault(x => x.Key == key);
    public InformationObjectVersion[] FindById(Guid id) => objects.Where(x => x.Key.Id == id)
        .OrderBy(x => x.CreatedAt).ToArray();
    public void Append(params InformationObjectVersion[] rows)
    {
        foreach (var row in rows)
        {
            if (objects.Any(x => x.Key == row.Key))
                throw FoundationException.Conflict("Версия объекта уже существует.", "version_conflict");
            objects.Add(row);
        }
    }
    public DraftObject[] ReadDrafts() => drafts.Values.ToArray();
    public DraftObject? FindDraft(Guid id) => drafts.GetValueOrDefault(id);
    public void SaveDraft(DraftObject draft) => drafts[draft.Id] = draft;
    public void DeleteDraft(Guid id) => drafts.Remove(id);
    public CounterpartyLink[] ReadLinks() => links.Values.ToArray();
    public void SaveLink(CounterpartyLink link) => links[(link.AgentA, link.AgentB)] = link;
    public AgentPolicyDefault? GetDefaultPolicy(string did) => defaults.GetValueOrDefault(did);
    public void SaveDefaultPolicy(AgentPolicyDefault policy) => defaults[policy.Did] = policy;
    public string? GetMetadata(string key) => metadata.GetValueOrDefault(key);
    public void SetMetadata(string key, string value) => metadata[key] = value;
    public IdempotencyRecord? FindIdempotency(string owner, string operation, string key) =>
        idempotency.GetValueOrDefault((owner, operation, key));
    public void SaveIdempotency(IdempotencyRecord record) =>
        idempotency[(record.OwnerDid, record.Operation, record.Key)] = record;
}

internal sealed class TestWorld : IDisposable
{
    public MemoryFoundationStore Store { get; } = new();
    private readonly ECDsa serviceKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly Dictionary<string, ECDsa> keys = new(StringComparer.Ordinal);
    public LocalSignatureService Signer { get; }
    public FoundationService Service { get; }
    public string A { get; }
    public string B { get; }
    public string C { get; }

    public TestWorld(ObjectTypeCatalog? catalog = null, IResearchRunner? runner = null)
    {
        A = AddKey();
        B = AddKey();
        C = AddKey();
        Signer = new LocalSignatureService(serviceKey, keys);
        Service = new FoundationService(Store, Signer, catalog, runner);
    }

    private string AddKey()
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var did = Viewer.Did(key);
        keys[did] = key;
        return did;
    }

    public FoundationService NewService(ISyntheticDatasetSeeder? seeder = null, IResearchRunner? runner = null,
        ObjectTypeCatalog? catalog = null) =>
        new(Store, Signer, catalog, runner, null, seeder);

    public void Dispose()
    {
        Signer.Dispose();
        foreach (var key in keys.Values) key.Dispose();
    }
}

/// <summary>Сценарии сервисной основы: версии, авторство, политики, контрагенты, запуск и отчёт.</summary>
public class FoundationTests
{
    private static PolicySpec Policy(bool view = true, bool use = true, bool derive = false, bool supplement = false) =>
        new(new Dictionary<string, bool>
        {
            [Rights.View] = view, [Rights.Use] = use, [Rights.Derive] = derive, [Rights.Supplement] = supplement
        });

    private static (ObjectView Material, ObjectView Question, ObjectView Research) ReadyResearch(TestWorld world,
        string actor, string title = "Исследование", string questionText = "Какой ответ?",
        string materialTitle = "Материал", string materialText = "Ответ: 42.", PolicySpec? policy = null)
    {
        var service = world.Service;
        var material = service.CreateMaterial(actor, new MaterialInput("document", materialTitle, "text/plain",
            materialText, Policy: policy));
        var started = service.StartResearch(actor, new StartResearchInput("empty", title, Policy: policy));
        var question = started.Question!;
        question = service.UpdateQuestion(actor, question.Key, new UpdateQuestionInput(questionText), question.Etag);
        question = service.AttachMaterial(actor, question.Key, new AttachMaterialInput(material.Key), question.Etag);
        var research = service.UpdateResearch(actor, started.Research.Key,
            new UpdateResearchInput(Questions: [question.Key]), started.Research.Etag);
        return (material, question, research);
    }

    /// <summary>Два исследования используют общий вопрос и независимо выбирают его версию.</summary>
    [Fact]
    public void ResearchesCanShareAnExactQuestionVersionAndAdvanceIndependently()
    {
        using var world = new TestWorld();
        var service = world.Service;
        var did = world.A;
        var (_, question, first) = ReadyResearch(world, did);
        var second = service.CreateObject(did, new GenericObjectInput(ObjectTypes.Research,
            FoundationContent.ToElement(new ResearchContent("Независимая проверка", [question.Key]))));
        Assert.NotEqual(first.Key.Id, second.Key.Id);
        Assert.Equal(question.Key, Assert.Single(first.Links));
        Assert.Equal(question.Key, Assert.Single(second.Links));

        var revised = service.UpdateQuestion(did, question.Key, new UpdateQuestionInput("Уточнение?"), question.Etag);
        var updated = service.UpdateResearch(did, first.Key,
            new UpdateResearchInput(Questions: [revised.Key]), first.Etag);
        Assert.Equal(revised.Key, Assert.Single(updated.Links));
        foreach (var research in new[] { first, second })
        {
            var stored = service.GetTyped(did, ObjectTypes.Research, research.Key);
            Assert.Equal(question.Key, Assert.Single(FoundationContent.Parse<ResearchContent>(stored.Content).Questions));
            Assert.Equal(question.Key, Assert.Single(stored.Links));
        }

        var run = service.RunResearch(did, second.Key);
        var snapshot = Assert.Single(FoundationContent.Parse<RunContent>(run.Run.Content).Questions);
        Assert.Equal(question.Key, snapshot.Question);
        Assert.Equal(FoundationContent.Parse<QuestionContent>(question.Content).Text, snapshot.Text);
    }

    /// <summary>Вопросы добавляются в конец состава, состав и порядок меняются списком, пустой состав запрещён.</summary>
    [Fact]
    public void ResearchAndTemplateAcceptMultipleQuestionsAndRejectEmptyComposition()
    {
        using var world = new TestWorld();
        var service = world.Service;
        var did = world.A;
        var policy = Policy(view: true, use: true, derive: true, supplement: true);
        var start = service.StartResearch(did, new StartResearchInput("empty", "Проверка", Policy: policy));
        var first = start.Question!.Key;
        var added = service.AddQuestionToResearch(did, start.Research.Key,
            new AddQuestionInput("Другой вопрос?"), start.Research.Etag);
        Assert.Equal(2, added.Research.Links.Length);
        Assert.Equal(first, added.Research.Links[0]);
        Assert.Equal(added.Question.Key, added.Research.Links[1]);
        Assert.Equal(first, Assert.Single(service.GetObject(did, start.Research.Key).Links));

        var donor = service.StartResearch(did, new StartResearchInput("empty", "Донор", Policy: policy));
        var third = donor.Question!.Key;
        var linked = service.LinkQuestionToResearch(did, added.Research.Key,
            new LinkQuestionInput(third), added.Research.Etag);
        Assert.Equal(3, linked.Links.Length);
        Assert.Equal(third, linked.Links[2]);
        Assert.Equal(422, Assert.Throws<FoundationException>(() => service.LinkQuestionToResearch(did, linked.Key,
            new LinkQuestionInput(third), linked.Etag)).Status);

        var reordered = service.UpdateResearch(did, linked.Key,
            new UpdateResearchInput(Questions: [third, first, added.Question.Key]), linked.Etag);
        Assert.Equal(new[] { third, first, added.Question.Key }, reordered.Links);
        Assert.Equal(3, service.GetObject(did, linked.Key).Links.Length);

        var count = world.Store.ReadObjects().Length;
        foreach (List<Address> questions in new List<Address>[]
                 { [], [first, added.Question.Key, first] })
        {
            Assert.Equal(422, Assert.Throws<FoundationException>(() => service.UpdateResearch(did, reordered.Key,
                new UpdateResearchInput(Questions: questions), reordered.Etag)).Status);
            foreach (var type in new[] { ObjectTypes.Research, ObjectTypes.Template })
            {
                var content = FoundationContent.ToElement(new { title = "Пример", questions });
                Assert.Equal(422, Assert.Throws<FoundationException>(() =>
                    service.CreateObject(did, new GenericObjectInput(type, content))).Status);
            }
        }
        Assert.Equal(count, world.Store.ReadObjects().Length);

        var template = service.CreateTemplateFromResearch(did, reordered.Key,
            new CreateTemplateInput("Заготовка с вопросами"));
        var templateContent = FoundationContent.Parse<TemplateContent>(
            service.GetTyped(did, ObjectTypes.Template, template.Key).Content);
        Assert.Equal(3, templateContent.Questions.Count);
        var fromTemplate = service.StartResearch(did, new StartResearchInput("template", Template: template.Key));
        var clonedContent = FoundationContent.Parse<ResearchContent>(
            service.GetTyped(did, ObjectTypes.Research, fromTemplate.Research.Key).Content);
        Assert.Equal(3, clonedContent.Questions.Count);
        Assert.Equal(3, clonedContent.Questions.Select(x => x.Id).Distinct().Count());
    }

    /// <summary>Архивное исследование с несколькими вопросами запускается без выбора одного.</summary>
    [Fact]
    public void LegacyResearchWithMultipleQuestionsRunsWithAllQuestions()
    {
        using var world = new TestWorld();
        var service = world.Service;
        var did = world.A;
        var (_, first, research) = ReadyResearch(world, did);
        var (_, second, _) = ReadyResearch(world, did);
        var legacy = world.Store.Find(research.Key)! with
        {
            Key = new Address(Guid.NewGuid(), 1),
            Previous = null,
            KnownAt = null,
            Content = FoundationContent.ToElement(new ResearchContent("Архив", [first.Key, second.Key])),
            Links = [first.Key, second.Key]
        };
        var hash = ObjectPayload.Hash(legacy);
        world.Store.Append(legacy with
        {
            PayloadHash = hash,
            Signatures = [world.Signer.Sign(did, hash, SignatureRoles.Author, legacy.CreatedAt)]
        });
        var archived = service.GetObject(did, legacy.Key);
        Assert.Equal(2, archived.Links.Length);
        var outcome = service.RunResearch(did, archived.Key);
        Assert.NotNull(outcome.Report);
        var run = FoundationContent.Parse<RunContent>(outcome.Run.Content);
        Assert.Equal(2, run.Questions.Length);
        var report = FoundationContent.Parse<ReportContent>(outcome.Report!.Content);
        Assert.Equal(2, report.Answers.Length);
        Assert.Equal(2, service.GetObject(did, legacy.Key).Links.Length);
    }

    /// <summary>Версии неизменяемы, ссылки фиксируют версию, подписи проверяются, новичок получает редактора.</summary>
    [Fact]
    public void VersionsLinksAndSignaturesAreImmutable()
    {
        using var world = new TestWorld();
        var a = world.A;
        var material = world.Service.CreateMaterial(a, new MaterialInput("document", "Документ", "text/plain", "Версия 1"));
        Assert.True(material.Key.Version.IsUuid);
        Assert.Equal(a, Assert.Single(material.Authors).Did);
        Assert.Equal(SignatureRoles.Author, material.Signatures[0].Role);
        Assert.True(material.Signatures[0].Verified);
        Assert.True(material.Policy.Fixed);
        Assert.Equal("author", material.Rights.Basis);
        Assert.True(material.Rights.Permissions[Rights.Supplement]);
        var future = DateTimeOffset.UtcNow.AddMinutes(1);
        var next = world.Service.UpdateMaterial(a, material.Key,
            new UpdateMaterialInput(Text: "Версия 2"), material.Etag);
        Assert.True(next.Key.Version.IsUuid);
        Assert.NotEqual(material.Key.Version, next.Key.Version);
        Assert.NotNull(next.KnownAt);
        Assert.True(next.KnownAt >= next.CreatedAt);
        Assert.Equal(material.Key, next.Previous);
        Assert.Equal(SignatureRoles.Editor, next.Signatures[0].Role);
        Assert.Equal(a, next.EditorDid);
        Assert.Equal(material.Policy.Permissions, next.Policy.Permissions);
        Assert.Equal(material.Policy.Id, next.Policy.Id);
        Assert.Equal("Версия 1", world.Service.GetObject(a, material.Key).Content.GetProperty("text").GetString());
        Assert.Equal("Версия 2", next.Content.GetProperty("text").GetString());
        Assert.True(next.Signatures[0].Verified);

        var stored = world.Store.Find(material.Key)!;
        Assert.True(world.Signer.Verify(stored.PayloadHash, stored.Signatures[0]));
        Assert.False(world.Signer.Verify(stored.PayloadHash, stored.Signatures[0] with { Signature = "AAAA" }));
        Assert.False(world.Signer.Verify(new string('0', 64), stored.Signatures[0]));

        // Ссылка вопроса продолжает указывать на старую версию, обновление материала её не меняет.
        var started = world.Service.StartResearch(a, new StartResearchInput("empty", "Исследование"));
        var question = world.Service.UpdateQuestion(a, started.Question!.Key,
            new UpdateQuestionInput("Вопрос"), started.Question!.Etag);
        question = world.Service.AttachMaterial(a, question.Key, new AttachMaterialInput(material.Key), question.Etag);
        var research = world.Service.UpdateResearch(a, started.Research.Key,
            new UpdateResearchInput(Questions: [question.Key]), started.Research.Etag);
        Assert.Equal(material.Key, JsonSerializer.Deserialize<QuestionContent>(
            world.Service.GetObject(a, question.Key).Content.GetRawText(), FoundationJson.Options)!.Materials[0]);
        var replaced = world.Service.ReplaceMaterialBinding(a, question.Key, material.Key.Id, new(next.Key),
            question.Etag);
        Assert.True(replaced.Key.Version.IsUuid);
        Assert.Equal(material.Key, JsonSerializer.Deserialize<QuestionContent>(
            world.Service.GetObject(a, question.Key).Content.GetRawText(), FoundationJson.Options)!.Materials[0]);
        Assert.Equal(question.Key, JsonSerializer.Deserialize<ResearchContent>(
            world.Service.GetObject(a, research.Key).Content.GetRawText(), FoundationJson.Options)!.Questions[0]);
    }

    /// <summary>Права read-only, скрытие без view, наследование и неизменность политики.</summary>
    [Fact]
    public void PoliciesFilterVisibilityAndInherit()
    {
        using var world = new TestWorld();
        var service = world.Service;
        var readOnly = Policy(view: true, use: true, derive: false, supplement: false);
        var material = service.CreateMaterial(world.A, new MaterialInput("document", "Общий", "text/plain", "Текст",
            Policy: readOnly));
        // Без связи чужой объект скрыт.
        Assert.Throws<FoundationException>(() => service.GetObject(world.B, material.Key));
        Assert.Empty(service.Search(world.B, "Общий", scope: "accessible").Items);
        service.AddCounterparty(world.B, world.A);
        var bView = service.GetObject(world.B, material.Key);
        Assert.Equal("policy", bView.Rights.Basis);
        Assert.True(bView.Rights.Permissions[Rights.Use]);
        Assert.False(bView.Rights.Permissions[Rights.Supplement]);
        var forbidden = Assert.Throws<FoundationException>(() => service.UpdateMaterial(world.B, material.Key,
            new UpdateMaterialInput(Text: "Чужое"), material.Etag));
        Assert.Equal(403, forbidden.Status);
        Assert.Contains(service.Environment(world.B, "Текст").Items, x => x.Object.Key == material.Key);
        var noUse = service.CreateMaterial(world.A, new MaterialInput("document", "Только просмотр", "text/plain",
            "Текст без права использования", Policy: Policy(view: true, use: false)));
        Assert.Equal(material.Key, service.GetObject(world.B, material.Key).Key);
        Assert.Equal(noUse.Key, service.GetObject(world.B, noUse.Key).Key);
        Assert.DoesNotContain(service.Environment(world.B).Items, x => x.Object.Key == noUse.Key);
        var bStart = service.StartResearch(world.B, new StartResearchInput("empty", "Объект Б"));
        Assert.Equal(403, Assert.Throws<FoundationException>(() => service.AttachMaterial(world.B,
            bStart.Question!.Key, new AttachMaterialInput(noUse.Key), bStart.Question!.Etag)).Status);
        var readOnlyStart = service.StartResearch(world.A, new StartResearchInput("empty", "Только чтение",
            Policy: readOnly));
        Assert.Equal(403, Assert.Throws<FoundationException>(() => service.DeriveQuestion(world.B,
            readOnlyStart.Question!.Key, new DeriveQuestionInput("Производный"))).Status);

        // Скрытый политикой объект не раскрывается даже при активной связи.
        var hidden = service.CreateMaterial(world.A, new MaterialInput("document", "Секрет", "text/plain", "Скрытый",
            Policy: Policy(view: false, use: true)));
        Assert.Equal(404, Assert.Throws<FoundationException>(() => service.GetObject(world.B, hidden.Key)).Status);
        Assert.DoesNotContain(service.Search(world.B, "Секрет").Items, x => x.Key == hidden.Key);
        Assert.DoesNotContain(service.Environment(world.B).Items, x => x.Object.Key == hidden.Key);

        // Вопрос по умолчанию наследует политику исследования; явная политика фиксируется только у новой части.
        var research = service.StartResearch(world.A, new StartResearchInput("empty", "Наследование",
            Policy: Policy(view: true, use: true, derive: true, supplement: false)));
        var inheritedQuestion = service.AddQuestionToResearch(world.A, research.Research.Key,
            new AddQuestionInput("Вопрос без политики", [], Policy: null), research.Research.Etag);
        Assert.Equal("inherited", inheritedQuestion.Question.Policy.Origin.Kind);
        Assert.Equal(research.Research.Key, inheritedQuestion.Question.Policy.Origin.From);
        Assert.Equal(research.Research.Policy.Permissions, inheritedQuestion.Question.Policy.Permissions);
        var explicitQuestion = service.AddQuestionToResearch(world.A, inheritedQuestion.Research.Key,
            new AddQuestionInput("Вопрос со своей политикой", [], Policy: Policy(view: false, use: false)),
            inheritedQuestion.Research.Etag);
        Assert.Equal("author_explicit", explicitQuestion.Question.Policy.Origin.Kind);
        Assert.Equal(world.A, explicitQuestion.Question.Policy.AuthorDid);
        Assert.Equal(research.Research.Policy.Permissions, inheritedQuestion.Question.Policy.Permissions);

        // Политика по умолчанию меняет только будущие объекты.
        var defaults = service.GetDefaultPolicy(world.A);
        var updated = service.SetDefaultPolicy(world.A, new DefaultPolicyInput(new Dictionary<string, bool>
        {
            [Rights.View] = false, [Rights.Use] = false, [Rights.Derive] = false, [Rights.Supplement] = false
        }), defaults.Etag);
        Assert.Equal(1, updated.Version);
        var old = service.GetObject(world.A, material.Key);
        Assert.True(old.Policy.Permissions[Rights.View]);
        var futureMaterial = service.CreateMaterial(world.A, new MaterialInput("document", "Будущий", "text/plain", "Т"));
        Assert.False(futureMaterial.Policy.Permissions[Rights.View]);
        Assert.Equal("author_default", futureMaterial.Policy.Origin.Kind);
    }

    /// <summary>Правка чужого вопроса фиксирует редактора, явная подпись добавляет соавтора.</summary>
    [Fact]
    public void EditorAndCoauthorAreDistinguished()
    {
        using var world = new TestWorld();
        var service = world.Service;
        var collaborative = Policy(view: true, use: true, derive: false, supplement: true);
        var material = service.CreateMaterial(world.A, new MaterialInput("document", "Материал", "text/plain", "Текст",
            Policy: collaborative));
        var started = service.StartResearch(world.A, new StartResearchInput("empty", "Совместное",
            Policy: collaborative));
        var question = service.UpdateQuestion(world.A, started.Question!.Key,
            new UpdateQuestionInput("Исходный текст"), started.Question!.Etag);
        var research = service.UpdateResearch(world.A, started.Research.Key,
            new UpdateResearchInput(Questions: [question.Key]), started.Research.Etag);
        service.AddCounterparty(world.B, world.A);

        var edited = service.UpdateQuestion(world.B, question.Key, new UpdateQuestionInput("Правка редактора"),
            question.Etag);
        Assert.True(edited.Key.Version.IsUuid);
        Assert.Equal(world.B, edited.EditorDid);
        Assert.Equal(world.A, Assert.Single(edited.Authors).Did);
        Assert.Equal(SignatureRoles.Editor, edited.Signatures[0].Role);
        Assert.Equal(collaborative.Permissions, edited.Policy.Permissions);

        var coauthored = service.CoauthorObject(world.B, edited.Key, edited.Etag);
        Assert.True(coauthored.Key.Version.IsUuid);
        Assert.Equal(2, coauthored.Authors.Length);
        Assert.Contains(coauthored.Authors, a => a.Did == world.B && a.Role == SignatureRoles.Coauthor);
        Assert.Contains(coauthored.Signatures, s => s.Role == SignatureRoles.Coauthor && s.SignerDid == world.B);

        // Обычное автосохранение после соавторства не добавляет новых авторов.
        var saved = service.UpdateQuestion(world.B, coauthored.Key, new UpdateQuestionInput("Ещё правка"),
            coauthored.Etag);
        Assert.Equal(2, saved.Authors.Length);
        Assert.Equal(world.B, saved.EditorDid);
        Assert.Equal("Исходный текст", JsonSerializer.Deserialize<QuestionContent>(
            service.GetObject(world.A, question.Key).Content.GetRawText(), FoundationJson.Options)!.Text);

        // Материал привязывается только с правом использования, но вопрос меняется с supplement.
        var bOwn = service.StartResearch(world.B, new StartResearchInput("empty", "Своё"));
        var bQuestion = service.UpdateQuestion(world.B, bOwn.Question!.Key, new UpdateQuestionInput("Вопрос Б"),
            bOwn.Question!.Etag);
        bQuestion = service.AttachMaterial(world.B, bQuestion.Key, new AttachMaterialInput(material.Key), bQuestion.Etag);
        Assert.Single(JsonSerializer.Deserialize<QuestionContent>(bQuestion.Content.GetRawText(),
            FoundationJson.Options)!.Materials);
        Assert.NotNull(research);
    }

    /// <summary>Контрагенты, окружение, скрытость, разрыв связи и сохранение уже использованной версии.</summary>
    [Fact]
    public void CounterpartiesEnvironmentAndRevocation()
    {
        using var world = new TestWorld();
        var service = world.Service;
        var shared = Policy(view: true, use: true, derive: true, supplement: false);
        var geo = JsonSerializer.SerializeToElement(new
        {
            type = "FeatureCollection",
            features = Array.Empty<object>()
        });
        var material = service.CreateMaterial(world.A, new MaterialInput("geojson", "Слой", "application/geo+json",
            "Слой берега", geo, Policy: shared));
        var other = service.CreateMaterial(world.A, new MaterialInput("document", "Другой", "text/plain",
            "Неиспользуемый", Policy: shared));
        var hidden = service.CreateMaterial(world.A, new MaterialInput("document", "Скрытый", "text/plain",
            "Скрытый текст", Policy: Policy(view: false, use: true, derive: true)));
        service.AddCounterparty(world.B, world.A);
        var env = service.Environment(world.B, type: ObjectTypes.Material);
        Assert.Contains(env.Items, x => x.Object.Key == material.Key && x.CounterpartyDid == world.A);
        Assert.DoesNotContain(env.Items, x => x.Object.Key == hidden.Key);
        Assert.Contains(service.Search(world.B, "Слой").Items, x => x.Key == material.Key);
        var page1 = service.Search(world.B, "", limit: 1);
        Assert.Single(page1.Items);
        Assert.NotNull(page1.NextCursor);
        var page2 = service.Search(world.B, "", limit: 1, cursor: page1.NextCursor);
        Assert.Single(page2.Items);
        Assert.NotEqual(page1.Items[0].Key, page2.Items[0].Key);

        // B использует версию материала в своём вопросе.
        var bStart = service.StartResearch(world.B, new StartResearchInput("empty", "Использование"));
        var bQuestion = service.AttachMaterial(world.B, bStart.Question!.Key, new AttachMaterialInput(material.Key),
            bStart.Question!.Etag);

        // Копия доступного исследования переносит содержание, авторов и политики, но не запуски.
        var (_, _, aResearch) = ReadyResearch(world, world.A, "Копируемое", "Вопрос А", "Материал А",
            "Текст ответа для запуска", shared);
        service.RunResearch(world.A, aResearch.Key);
        var copy = service.StartResearch(world.B, new StartResearchInput("copy", SourceResearch: aResearch.Key));
        Assert.NotNull(copy.Research.DerivedFrom);
        Assert.Contains(copy.Research.Authors, a => a.Did == world.A && a.Origin == "inherited");
        Assert.Contains(copy.Research.Authors, a => a.Did == world.B && a.Role == SignatureRoles.Coauthor);
        Assert.Equal("derived", copy.Research.Policy.Origin.Kind);
        Assert.Equal(aResearch.Key, copy.Research.Policy.Origin.From);
        Assert.Empty(service.ListRuns(world.B, copy.Research.Key.Id).Items);
        var copyContent = JsonSerializer.Deserialize<ResearchContent>(copy.Research.Content.GetRawText(),
            FoundationJson.Options)!;
        var copiedQuestion = service.GetObject(world.B, copyContent.Questions[0]);
        var copiedContent = JsonSerializer.Deserialize<QuestionContent>(copiedQuestion.Content.GetRawText(),
            FoundationJson.Options)!;
        var copiedMaterial = service.GetObject(world.B, copiedContent.Materials[0]);
        Assert.NotEqual(material.Key.Id, copiedMaterial.Key.Id);
        Assert.Contains(copiedQuestion.Authors, a => a.Did == world.A && a.Origin == "inherited");
        Assert.Equal("derived", copiedMaterial.Policy.Origin.Kind);

        // После разрыва связи новые объекты скрыты, но уже использованная версия остаётся доступной.
        var aQuestionAddress = JsonSerializer.Deserialize<ResearchContent>(aResearch.Content.GetRawText(),
            FoundationJson.Options)!.Questions[0];
        service.RevokeCounterparty(world.B, world.A);
        Assert.Equal(404, Assert.Throws<FoundationException>(() => service.GetObject(world.B, other.Key)).Status);
        Assert.DoesNotContain(service.Environment(world.B).Items, x => x.CounterpartyDid == world.A);
        Assert.DoesNotContain(service.Search(world.B, "Другой", scope: "accessible").Items, x => x.Key == other.Key);
        var used = service.GetObject(world.B, material.Key);
        Assert.Equal(material.Key, used.Key);
        Assert.NotEmpty(JsonSerializer.Deserialize<QuestionContent>(
            service.GetObject(world.B, bQuestion.Key).Content.GetRawText(), FoundationJson.Options)!.Materials);

        // Повторное добавление скрытого вопроса по ссылке отклоняется без раскрытия.
        Assert.Equal(404, Assert.Throws<FoundationException>(() => service.LinkQuestionToResearch(world.B,
            bStart.Research.Key, new LinkQuestionInput(aQuestionAddress),
            service.GetObject(world.B, bStart.Research.Key).Etag)).Status);
    }

    /// <summary>Запуск блокируется условиями готовности, фиксирует снимок, отчёт подписан и доступен по политике.</summary>
    [Fact]
    public void RunReportSnapshotAndDivergence()
    {
        using var world = new TestWorld();
        var service = world.Service;
        var started = service.StartResearch(world.A, new StartResearchInput("empty", ""));
        var empty = Assert.Throws<FoundationException>(() => service.RunResearch(world.A, started.Research.Key));
        Assert.Equal(422, empty.Status);
        Assert.Equal("validation_failed", empty.Code);
        Assert.NotNull(empty.FieldErrors);
        Assert.Contains("title", empty.FieldErrors!.Keys);
        Assert.Contains("questions[0].text", empty.FieldErrors.Keys);
        Assert.Contains("questions[0].materials", empty.FieldErrors.Keys);
        Assert.DoesNotContain(world.Store.ReadObjects(), x => x.Type == ObjectTypes.Run);

        var (material, question, research) = ReadyResearch(world, world.A, "Отчётное", "Какой ответ?",
            "Источник", "Текст источника с ответом 42.", Policy(view: true, use: true, derive: true, supplement: false));
        var outcome = service.RunResearch(world.A, research.Key);
        Assert.NotNull(outcome.Report);
        Assert.Equal(RunStates.Succeeded, outcome.Run.Content.GetProperty("state").GetString());
        var runContent = JsonSerializer.Deserialize<RunContent>(outcome.Run.Content.GetRawText(),
            FoundationJson.Options)!;
        Assert.Equal(research.Key, runContent.Research);
        Assert.Equal(world.A, runContent.ExecutorDid);
        var runQuestion = Assert.Single(runContent.Questions);
        Assert.Equal(question.Key, runQuestion.Question);
        Assert.Equal(material.Key, Assert.Single(runQuestion.Materials).Material);
        Assert.Single(runQuestion.Materials[0].Authors);
        Assert.True(runQuestion.Materials[0].Policy.Fixed);
        Assert.Equal(world.A, Assert.Single(runQuestion.Authors).Did);
        var report = Assert.IsType<ObjectView>(outcome.Report);
        Assert.Equal(ObjectTypes.Report, report.Type);
        Assert.Equal(world.A, Assert.Single(report.Authors).Did);
        Assert.Equal(world.A, Assert.Single(report.Signatures).SignerDid);
        Assert.True(report.Signatures[0].Verified);
        var content = JsonSerializer.Deserialize<ReportContent>(report.Content.GetRawText(), FoundationJson.Options)!;
        var answer = Assert.Single(content.Answers);
        Assert.Equal(question.Key, answer.Question);
        Assert.Equal("Какой ответ?", answer.QuestionText);
        Assert.Contains(answer.Status, ReportStatuses.All);
        Assert.InRange(answer.Confidence, 0, 1);
        Assert.False(string.IsNullOrWhiteSpace(answer.ConfidenceExplanation));
        Assert.False(string.IsNullOrWhiteSpace(answer.Answer));
        var evidence = Assert.Single(answer.Evidence);
        Assert.Equal(material.Key, evidence.Material);
        Assert.Equal(world.A, evidence.MaterialAuthorDid);
        Assert.True(world.Signer.Verify(world.Store.Find(material.Key)!.PayloadHash, evidence.MaterialSignature));

        var reportView = service.GetReport(world.A, report.Key);
        Assert.Equal(1, reportView.Summary.QuestionCount);
        Assert.Equal(1, reportView.Summary.AnsweredCount);
        Assert.Equal(1, reportView.Summary.EvidenceCount);

        // Доступ к отчёту проверяется политиками исследования, доказательств и связью.
        Assert.Equal(404, Assert.Throws<FoundationException>(() => service.GetReport(world.B, report.Key)).Status);
        service.AddCounterparty(world.B, world.A);
        Assert.Equal(report.Key, service.GetReport(world.B, report.Key).Report.Key);
        Assert.Contains(service.Search(world.B, "Источник").Items, x => x.Key == material.Key);

        // Скрытое доказательство закрывает отчёт для постороннего, но не для автора.
        var secretMaterial = service.CreateMaterial(world.A, new MaterialInput("document", "Закрытый источник",
            "text/plain", "Закрытые данные", Policy: Policy(view: false, use: true)));
        var secretStart = service.StartResearch(world.A, new StartResearchInput("empty", "Закрытый отчёт"));
        var secretQuestion = service.UpdateQuestion(world.A, secretStart.Question!.Key,
            new UpdateQuestionInput("Закрытый вопрос"), secretStart.Question!.Etag);
        secretQuestion = service.AttachMaterial(world.A, secretQuestion.Key, new AttachMaterialInput(secretMaterial.Key),
            secretQuestion.Etag);
        var secretResearch = service.UpdateResearch(world.A, secretStart.Research.Key,
            new UpdateResearchInput(Questions: [secretQuestion.Key]), secretStart.Research.Etag);
        var secretRun = service.RunResearch(world.A, secretResearch.Key);
        Assert.NotNull(secretRun.Report);
        Assert.NotNull(service.GetReport(world.A, secretRun.Report!.Key));
        Assert.Equal(404, Assert.Throws<FoundationException>(() =>
            service.GetReport(world.B, secretRun.Report!.Key)).Status);

        // История запусков и расхождение после изменения исследования.
        var history = service.ListRuns(world.A, research.Key.Id);
        Assert.Single(history.Items, x => x.Run == outcome.Run.Key && x.State == RunStates.Succeeded &&
                                          x.Research == research.Key && x.ExecutorDid == world.A &&
                                          x.Report == report.Key);
        var noDivergence = service.GetDivergence(world.A, research.Key.Id);
        Assert.False(noDivergence.Diverged);
        var renamed = service.UpdateResearch(world.A, research.Key, new UpdateResearchInput(Title: "Новое название"),
            research.Etag);
        Assert.True(renamed.Key.Version.IsUuid);
        var divergence = service.GetDivergence(world.A, research.Key.Id);
        Assert.True(divergence.Diverged);
        Assert.Contains(divergence.Changes, x => x.Code == "title_changed");
        Assert.Equal(report.Key, divergence.LastRun!.Report);
        Assert.Equal(report.Content.GetRawText(), service.GetObject(world.A, report.Key).Content.GetRawText());
        Assert.Equal(RunStates.Succeeded, world.Store.Find(outcome.Run.Key)!.Content.GetProperty("state").GetString());
    }

    /// <summary>Черновики позволяют задать политику до подписи; после подписи политика фиксируется.</summary>
    [Fact]
    public void DraftPolicyIsEditableBeforeSignatureOnly()
    {
        using var world = new TestWorld();
        var service = world.Service;
        var material = service.CreateMaterial(world.A, new MaterialInput("document", "Материал", "text/plain", "Текст"));
        var draft = service.CreateDraft(world.A, new DraftInput(ObjectTypes.Question,
            FoundationContent.ToElement(new QuestionContent("Черновик", [material.Key])), InheritFrom: material.Key));
        Assert.Equal("draft", draft.Status);
        Assert.False(draft.Policy.Fixed);
        Assert.Equal("inherited", draft.Policy.Origin.Kind);
        Assert.Equal(404, Assert.Throws<FoundationException>(() => service.GetDraft(world.B, draft.Id)).Status);
        var updated = service.UpdateDraft(world.A, draft.Id, new UpdateDraftInput(
            Policy: Policy(view: false, use: true, derive: false, supplement: false)), draft.Etag);
        Assert.Equal("author_explicit", updated.Policy.Origin.Kind);
        Assert.False(updated.Policy.Permissions[Rights.View]);
        Assert.Equal(412, Assert.Throws<FoundationException>(() => service.UpdateDraft(world.A, draft.Id,
            new UpdateDraftInput(Policy: Policy()), draft.Etag)).Status);
        var signed = service.SignDraft(world.A, draft.Id);
        Assert.True(signed.Key.Version.IsUuid);
        Assert.True(signed.Policy.Fixed);
        Assert.NotNull(signed.Policy.FixedAt);
        Assert.False(signed.Policy.Permissions[Rights.View]);
        Assert.Equal(world.A, signed.Signatures[0].SignerDid);
        Assert.Throws<FoundationException>(() => service.GetDraft(world.A, draft.Id));

        // Шаблон и старт из шаблона не переносят запуски.
        var (_, _, research) = ReadyResearch(world, world.A, "Шаблонное", "Вопрос шаблона", "Материал шаблона",
            policy: Policy(view: true, use: true, derive: true));
        service.RunResearch(world.A, research.Key);
        var template = service.CreateTemplateFromResearch(world.A, research.Key,
            new CreateTemplateInput("Заготовка"));
        Assert.Equal(ObjectTypes.Template, template.Type);
        Assert.Equal(world.A, Assert.Single(template.Signatures).SignerDid);
        Assert.Equal(SignatureRoles.Author, template.Signatures[0].Role);
        Assert.True(template.Signatures[0].Verified);
        Assert.Contains(service.ListTemplates(world.A).Items, x => x.Key == template.Key);
        Assert.Equal(404, Assert.Throws<FoundationException>(() =>
            service.StartResearch(world.B, new StartResearchInput("template", Template: template.Key))).Status);
        service.AddCounterparty(world.B, world.A);
        var fromTemplate = service.StartResearch(world.B, new StartResearchInput("template", Template: template.Key));
        Assert.Equal(ObjectTypes.Research, fromTemplate.Research.Type);
        Assert.NotNull(fromTemplate.Research.DerivedFrom);
        Assert.Empty(service.ListRuns(world.B, fromTemplate.Research.Key.Id).Items);
    }

    /// <summary>Идемпотентность, ETag и проверка расширяемых видов и прав.</summary>
    [Fact]
    public void IdempotencyEtagAndExtensibility()
    {
        using var world = new TestWorld();
        var service = world.Service;
        var replay = service.Idempotency.Execute<string>(world.A, "op", "key-1", new { value = 1 }, 201, () =>
            ("result", "/location"));
        Assert.False(replay.Replayed);
        Assert.Equal("result", replay.Value);
        var again = service.Idempotency.Execute<string>(world.A, "op", "key-1", new { value = 1 }, 201, () =>
            throw new InvalidOperationException("Не должно выполняться"));
        Assert.True(again.Replayed);
        Assert.Equal("result", again.Value);
        Assert.Equal(409, Assert.Throws<FoundationException>(() => service.Idempotency.Execute<string>(world.A, "op",
            "key-1", new { value = 2 }, 201, () => ("other", null))).Status);
        Assert.Equal(400, Assert.Throws<FoundationException>(() => service.Idempotency.Execute<string>(world.A, "op",
            null, new { value = 1 }, 201, () => ("x", null))).Status);

        var startInput = new StartResearchInput("empty", "Идемпотентное исследование");
        var firstStart = service.Idempotency.Execute<StartResearchResult>(world.A, "research.start", "start-1",
            startInput, 201, () => (service.StartResearch(world.A, startInput), "/research"));
        var replayStart = service.Idempotency.Execute<StartResearchResult>(world.A, "research.start", "start-1",
            startInput, 201, () => throw new InvalidOperationException("Не должно выполняться"));
        Assert.True(replayStart.Replayed);
        Assert.Equal(firstStart.Value.Research.Key, replayStart.Value.Research.Key);
        Assert.Equal(firstStart.Value.Research.Etag, replayStart.Value.Research.Etag);
        Assert.Equal(firstStart.Value.Question!.Key, replayStart.Value.Question!.Key);

        var material = service.CreateMaterial(world.A, new MaterialInput("document", "Документ", "text/plain", "Т"));
        Assert.Equal(412, Assert.Throws<FoundationException>(() => service.UpdateMaterial(world.A, material.Key,
            new UpdateMaterialInput(Text: "Новое"), "\"wrong\"")).Status);
        Assert.Equal(400, Assert.Throws<FoundationException>(() => service.UpdateMaterial(world.A, material.Key,
            new UpdateMaterialInput(Text: "Новое"), null)).Status);

        var catalog = ObjectTypeCatalog.CreateDefault();
        catalog.Register(new ObjectTypeDefinition("note",
            e => e.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? [] : ["body_required"]));
        using var extended = new TestWorld(catalog);
        var note = extended.Service.CreateObject(extended.A, new GenericObjectInput("note",
            JsonSerializer.SerializeToElement(new { body = "Текст заметки" })));
        Assert.Equal("note", note.Type);
        Assert.True(note.Signatures[0].Verified);
        Assert.Equal(422, Assert.Throws<FoundationException>(() => extended.Service.CreateObject(extended.A,
            new GenericObjectInput("note", JsonSerializer.SerializeToElement(new { wrong = 1 })))).Status);
    }

    /// <summary>Утверждение ссылается на результаты разных исследований, хранит политики источников и версионируется.</summary>
    [Fact]
    public void StatementLinksResultsWithDifferentPoliciesAndCreatesNewVersion()
    {
        using var world = new TestWorld();
        var service = world.Service;
        var shared = Policy(view: true, use: true, derive: true, supplement: false);
        var (materialA, questionA, researchA) = ReadyResearch(world, world.A, "Исследование А",
            "Вопрос А?", "Материал А", "Ответ А: 42.", Policy(view: true, use: true, derive: false, supplement: true));
        var (materialB, questionB, researchB) = ReadyResearch(world, world.B, "Исследование Б",
            "Вопрос Б?", "Материал Б", "Ответ Б: 25.", shared);
        var outcomeA = service.RunResearch(world.A, researchA.Key);
        var outcomeB = service.RunResearch(world.B, researchB.Key);
        service.AddCounterparty(world.A, world.B);

        var created = service.CreateStatement(world.A, new CreateStatementInput(
            "Совместное утверждение", "Ответ А и ответ Б согласованы.",
            [
                new StatementResultInput(outcomeA.Report!.Key, questionA.Key, outcomeA.Run.Key, researchA.Key),
                new StatementResultInput(outcomeB.Report!.Key, questionB.Key, outcomeB.Run.Key, researchB.Key)
            ], Policy: Policy(view: true, use: true, derive: false, supplement: false)));
        Assert.Equal(ObjectTypes.Statement, created.Type);
        Assert.True(created.Key.Version.IsUuid);
        Assert.True(created.Signatures[0].Verified);
        Assert.Equal(world.A, Assert.Single(created.Authors).Did);
        Assert.True(created.Policy.Fixed);
        var content = JsonSerializer.Deserialize<StatementContent>(created.Content.GetRawText(),
            FoundationJson.Options)!;
        Assert.Equal(2, content.Results.Length);
        Assert.Equal("Совместное утверждение", content.Title);
        var sourceA = content.Results[0];
        var sourceB = content.Results[1];
        Assert.Equal(researchA.Key, new Address(sourceA.Research.Id, sourceA.Research.Version));
        Assert.Equal(researchB.Key, new Address(sourceB.Research.Id, sourceB.Research.Version));
        Assert.NotEqual(sourceA.Research.Policy.Id, sourceB.Research.Policy.Id);
        Assert.Equal(shared.Permissions, sourceB.Research.Policy.Permissions);
        Assert.Equal(questionA.Key, new Address(sourceA.Question.Id, sourceA.Question.Version));
        Assert.Equal(outcomeA.Run.Key, new Address(sourceA.Run.Id, sourceA.Run.Version));
        Assert.Equal(outcomeA.Report!.Key, new Address(sourceA.Result.Id, sourceA.Result.Version));
        Assert.Equal(1, sourceA.Run.Number);
        Assert.Equal(ReportStatuses.Answered, sourceA.Status);
        var evidenceA = Assert.Single(sourceA.Evidence);
        Assert.Equal(materialA.Key, evidenceA.Material);
        Assert.True(evidenceA.Signature.Verified);
        Assert.Equal(evidenceA.Policy.Id, created.Content.GetProperty("results")[0].GetProperty("evidence")[0]
            .GetProperty("policy").GetProperty("id").GetString());
        Assert.Equal(shared.Permissions, sourceB.Evidence[0].Policy.Permissions);
        Assert.Equal(materialB.Key, sourceB.Evidence[0].Material);
        Assert.Contains(researchA.Key, created.Links);
        Assert.Contains(researchB.Key, created.Links);
        Assert.Contains(materialA.Key, created.Links);
        Assert.Contains(materialB.Key, created.Links);
        Assert.Contains(outcomeA.Report!.Key, created.Links);
        Assert.Contains(outcomeB.Report!.Key, created.Links);

        Assert.Contains(service.ListStatements(world.A).Items, x => x.Key == created.Key);
        Assert.Equal(created.Key, service.GetTyped(world.A, ObjectTypes.Statement, created.Key).Key);
        Assert.Equal(404, Assert.Throws<FoundationException>(() =>
            service.GetTyped(world.C, ObjectTypes.Statement, created.Key)).Status);
        service.AddCounterparty(world.B, world.A);
        Assert.Equal(created.Key, service.GetTyped(world.B, ObjectTypes.Statement, created.Key).Key);
        Assert.Equal(403, Assert.Throws<FoundationException>(() =>
            service.CreateStatement(world.B, new CreateStatementInput("Чужое обновление", "Текст",
                [new StatementResultInput(outcomeA.Report!.Key, questionA.Key)], BasedOn: created.Key))).Status);

        var updated = service.CreateStatement(world.A, new CreateStatementInput(
            "Обновлённое утверждение", "Уточнённый вывод по результату А.",
            [new StatementResultInput(outcomeA.Report!.Key, questionA.Key)],
            BasedOn: created.Key));
        Assert.True(updated.Key.Version.IsUuid);
        Assert.Equal(created.Key, updated.Previous);
        Assert.Equal(created.Policy.Id, updated.Policy.Id);
        Assert.Equal(created.Authors.Select(a => a.Did), updated.Authors.Select(a => a.Did));
        Assert.Equal(world.A, updated.EditorDid);
        Assert.Equal(SignatureRoles.Editor, updated.Signatures[0].Role);
        Assert.Single(JsonSerializer.Deserialize<StatementContent>(updated.Content.GetRawText(),
            FoundationJson.Options)!.Results);
        Assert.Equal(created.Content.GetRawText(), service.GetTyped(world.A, ObjectTypes.Statement, created.Key)
            .Content.GetRawText());
        Assert.Equal(1, service.ListStatements(world.A).Items.Count(x => x.Key.Id == created.Key.Id));

        // Изменение исследования не переписывает уже подписанное утверждение.
        service.UpdateResearch(world.A, researchA.Key, new UpdateResearchInput(Title: "Новое название А"),
            researchA.Etag);
        var stored = JsonSerializer.Deserialize<StatementContent>(
            service.GetTyped(world.A, ObjectTypes.Statement, updated.Key).Content.GetRawText(),
            FoundationJson.Options)!;
        Assert.Equal(researchA.Key.Version, stored.Results[0].Research.Version);
    }

    /// <summary>Утверждение-контекст переносит только содержание и ссылки и позволяет решить вопрос без материалов.</summary>
    [Fact]
    public void StatementContextIsLightweightAndUsableInFurtherResearch()
    {
        using var world = new TestWorld();
        var service = world.Service;
        var (_, questionA, researchA) = ReadyResearch(world, world.A, "База утверждения", "Что известно?",
            "Источник", "Известно, что ширина зоны 50 метров.");
        var outcome = service.RunResearch(world.A, researchA.Key);
        var statement = service.CreateStatement(world.A, new CreateStatementInput(
            "Ширина зоны", "Ширина охранной зоны составляет 50 метров.",
            [new StatementResultInput(outcome.Report!.Key, questionA.Key, outcome.Run.Key, researchA.Key)]));

        var started = service.StartResearch(world.B, new StartResearchInput("empty", "Следующее исследование"));
        service.AddCounterparty(world.B, world.A);
        var context = new StatementContext(statement.Key.Id, statement.Key.Version, "подмена", "подмена", []);
        var question = service.UpdateQuestion(world.B, started.Question!.Key,
            new UpdateQuestionInput("Какая ширина зоны?", [context]), started.Question!.Etag);
        var content = JsonSerializer.Deserialize<QuestionContent>(question.Content.GetRawText(),
            FoundationJson.Options)!;
        var storedContext = Assert.Single(content.Statements!);
        Assert.Equal(statement.Key.Id, storedContext.Id);
        Assert.Equal(statement.Key.Version, storedContext.Version);
        Assert.Equal("Ширина зоны", storedContext.Title);
        Assert.Equal("Ширина охранной зоны составляет 50 метров.", storedContext.Text);
        var link = Assert.Single(storedContext.ResearchLinks);
        Assert.Equal(researchA.Key, link.Research);
        Assert.Equal("База утверждения", link.Title);
        Assert.DoesNotContain("evidence", question.Content.GetRawText());
        Assert.DoesNotContain("results", question.Content.GetRawText());
        Assert.Contains(statement.Key, question.Links);

        // Следующее исследование использует только контекст утверждения, без собственных материалов.
        var research = service.UpdateResearch(world.B, started.Research.Key,
            new UpdateResearchInput(Questions: [question.Key]), started.Research.Etag);
        var nextRun = service.RunResearch(world.B, research.Key);
        Assert.NotNull(nextRun.Report);
        var runContent = JsonSerializer.Deserialize<RunContent>(nextRun.Run.Content.GetRawText(),
            FoundationJson.Options)!;
        var snapshot = Assert.Single(runContent.Questions);
        Assert.Empty(snapshot.Materials);
        var snapshotContext = Assert.Single(snapshot.Statements!);
        Assert.Equal(statement.Key.Id, snapshotContext.Id);
        Assert.Contains(statement.Key, nextRun.Run.Links);
        var report = JsonSerializer.Deserialize<ReportContent>(nextRun.Report!.Content.GetRawText(),
            FoundationJson.Options)!;
        var answer = Assert.Single(report.Answers);
        Assert.Equal(ReportStatuses.Answered, answer.Status);
        Assert.Contains("50 метров", answer.Answer);
        Assert.Empty(answer.Evidence);

        // Обновление текста сохраняет контекст; привязка материала также его не теряет.
        var renamed = service.UpdateQuestion(world.B, question.Key,
            new UpdateQuestionInput(Text: "Уточнённый вопрос?"), question.Etag);
        var renamedContent = JsonSerializer.Deserialize<QuestionContent>(renamed.Content.GetRawText(),
            FoundationJson.Options)!;
        Assert.Equal("Уточнённый вопрос?", renamedContent.Text);
        Assert.Single(renamedContent.Statements!);
        var material = service.CreateMaterial(world.B, new MaterialInput("document", "Дополнение", "text/plain", "Текст"));
        var withMaterial = service.AttachMaterial(world.B, renamed.Key, new AttachMaterialInput(material.Key),
            renamed.Etag);
        var withMaterialContent = JsonSerializer.Deserialize<QuestionContent>(withMaterial.Content.GetRawText(),
            FoundationJson.Options)!;
        Assert.Single(withMaterialContent.Materials);
        Assert.Single(withMaterialContent.Statements!);

        // Копия вопроса переносит лёгкий контекст, но не результаты и доказательства утверждения.
        var copy = service.StartResearch(world.B, new StartResearchInput("copy", SourceResearch: research.Key));
        var copyQuestions = JsonSerializer.Deserialize<ResearchContent>(copy.Research.Content.GetRawText(),
            FoundationJson.Options)!.Questions;
        var copiedQuestion = service.GetTyped(world.B, ObjectTypes.Question, copyQuestions[0]);
        var copiedContent = JsonSerializer.Deserialize<QuestionContent>(copiedQuestion.Content.GetRawText(),
            FoundationJson.Options)!;
        Assert.Equal(storedContext.Text, Assert.Single(copiedContent.Statements!).Text);
        Assert.Equal(statement.Key, Assert.Single(copiedQuestion.Links));
        Assert.DoesNotContain("evidence", copiedQuestion.Content.GetRawText());

        // Скрытое без связи утверждение нельзя добавить контекстом.
        var outsider = service.StartResearch(world.C, new StartResearchInput("empty", "Закрытое"));
        Assert.Equal(404, Assert.Throws<FoundationException>(() => service.UpdateQuestion(world.C,
            outsider.Question!.Key, new UpdateQuestionInput(Statements: [context]), outsider.Question!.Etag)).Status);
    }

    /// <summary>Все способы создания вопроса сохраняют проверенный контекст и порядок связей.</summary>
    [Fact]
    public void QuestionCreationUsesStoredContextsAndOrderedLinks()
    {
        using var world = new TestWorld();
        var service = world.Service;
        var did = world.A;
        var (material, source, research) = ReadyResearch(world, did, "Основание", "Вопрос?", "Документ", "Текст");
        var run = service.RunResearch(did, research.Key);
        var statement = service.CreateStatement(did, new CreateStatementInput("Вывод", "Проверенный текст",
            [new StatementResultInput(run.Report!.Key, source.Key)]));
        var context = new StatementContext(statement.Key.Id, statement.Key.Version, "Подмена", "Подмена", []);
        var content = FoundationContent.ToElement(new QuestionContent("Вопрос?", [material.Key], 0, [context]));
        var draft = service.CreateDraft(did, new DraftInput(ObjectTypes.Question, content));
        var added = service.AddQuestionToResearch(did, research.Key,
            new AddQuestionInput("Вопрос?", [material.Key], Statements: [context]), research.Etag);
        var generic = new GenericObjectInput(ObjectTypes.Question, content, Links: [statement.Key]);
        ObjectView[] questions =
        [
            added.Question,
            service.CreateObject(did, generic),
            service.SignDraft(did, draft.Id),
            service.DeriveQuestion(did, added.Question.Key, new DeriveQuestionInput())
        ];
        foreach (var question in questions)
        {
            Assert.Equal(new[] { material.Key, statement.Key }, question.Links.ToArray());
            var stored = Assert.Single(FoundationContent.Parse<QuestionContent>(question.Content).Statements!);
            Assert.Equal("Проверенный текст", stored.Text);
            Assert.Equal(research.Key, Assert.Single(stored.ResearchLinks).Research);
            Assert.True(Assert.Single(question.Signatures).Verified);
        }

        Assert.Equal(422, Assert.Throws<FoundationException>(() =>
            service.CreateObject(did, generic with { Links = [research.Key] })).Status);
        Assert.Equal(422, Assert.Throws<FoundationException>(() => service.UpdateQuestion(did, added.Question.Key,
            new UpdateQuestionInput(Statements: [context, context]), added.Question.Etag)).Status);
    }

    /// <summary>Схема и валидация утверждения отклоняют пустые и некорректные основания.</summary>
    [Fact]
    public void StatementContentSchemaIsFormal()
    {
        var catalog = ObjectTypeCatalog.CreateDefault();
        var address = new Address(Guid.NewGuid(), 1);
        var now = DateTimeOffset.UtcNow;
        var authors = ImmutableArray.Create(new AuthorRecord("did:test:a", SignatureRoles.Author, now, 1, "signature"));
        var policy = PolicyDocument.Create(new Dictionary<string, bool>
        {
            [Rights.View] = true, [Rights.Use] = true, [Rights.Derive] = false, [Rights.Supplement] = false
        }, "did:test:a", new PolicyOrigin("author_default"), now);
        var signature = new SignatureRecord("did:test:a", SignatureRoles.Author, now,
            LocalSignatureService.AlgorithmName, "did:test:a", SignatureSchemes.Did, new string('a', 64), "AAAA", true);
        var evidence = new StatementEvidenceRecord("Фрагмент", address, "Материал", "document", authors,
            "did:test:a", signature, policy);
        var source = new StatementResultSource(
            new StatementResearchSource(address.Id, address.Version, "Исследование", policy),
            new StatementQuestionSource(address.Id, address.Version, "Вопрос?", authors),
            new StatementRunSource(address.Id, address.Version, 1, now, now, "did:test:a"),
            new StatementResultInfo(address.Id, address.Version, now, "did:test:a", null, signature),
            ReportStatuses.Answered, 0.5, "Пояснение.", "Ответ.", [evidence]);
        var statement = new StatementContent("Утверждение", "Содержание.", [source]);
        Assert.Empty(FoundationContent.Validate(ObjectTypes.Statement, FoundationContent.ToElement(statement), catalog));
        Assert.NotEmpty(FoundationContent.Validate(ObjectTypes.Statement,
            FoundationContent.ToElement(statement with { Results = [] }), catalog));
        Assert.NotEmpty(FoundationContent.Validate(ObjectTypes.Statement,
            FoundationContent.ToElement(statement with { Title = " " }), catalog));
        Assert.NotEmpty(FoundationContent.Validate(ObjectTypes.Statement,
            FoundationContent.ToElement(statement with { Results = [source with { Status = "arbitrary" }] }), catalog));
        Assert.NotEmpty(FoundationContent.Validate(ObjectTypes.Statement,
            FoundationContent.ToElement(statement with { Results = [source with { Confidence = 2 }] }), catalog));
        Assert.NotEmpty(FoundationContent.Validate(ObjectTypes.Statement,
            FoundationContent.ToElement(statement with
            {
                Results = [source with { Evidence = [evidence with { Policy = null! }] }]
            }), catalog));
    }

    /// <summary>Синтетический набор создаётся один раз, содержит геослои, контрагентов, запуски, утверждения и скрытые данные.</summary>
    [Fact]
    public void SyntheticDatasetIsCompleteAndIdempotent()
    {
        using var world = new TestWorld();
        var seeder = new SyntheticDatasetSeeder(world.Store, world.Signer, ObjectTypeCatalog.CreateDefault(),
            new DeterministicResearchRunner());
        var service = world.NewService(seeder);
        var research = service.ListResearch(world.A);
        Assert.NotEmpty(research.Items);
        var own = research.Items.Where(x => x.HomeDid == world.A).ToList();
        Assert.NotEmpty(own);
        var researchWithRun = own.First(x => x.Content.GetRawText().Contains("охранная зона"));
        var history = service.ListRuns(world.A, researchWithRun.Key.Id);
        Assert.NotEmpty(history.Items);
        Assert.All(history.Items, item => Assert.NotNull(item.Report));
        var environment = service.Environment(world.A, type: ObjectTypes.Material);
        Assert.NotEmpty(environment.Items);
        Assert.Contains(environment.Items, x => x.Object.Content.GetRawText().Contains("FeatureCollection"));
        Assert.DoesNotContain(service.Search(world.A, "Закрытый", scope: "accessible").Items,
            x => x.Content.GetRawText().Contains("Закрытый"));
        Assert.NotEmpty(service.ListTemplates(world.A).Items);
        var statements = service.ListStatements(world.A);
        var seededStatement = Assert.Single(statements.Items, x => x.HomeDid == world.A);
        var statementContent = JsonSerializer.Deserialize<StatementContent>(seededStatement.Content.GetRawText(),
            FoundationJson.Options)!;
        Assert.Equal(2, statementContent.Results.Length);
        Assert.NotEqual(statementContent.Results[0].Research.Id, statementContent.Results[1].Research.Id);
        var seedAgain = service.EnsureSyntheticData(world.A);
        Assert.True(seedAgain.AlreadyPresent);
        var allSignaturesValid = world.Store.ReadObjects().All(v =>
            v.Signatures.All(s => world.Signer.Verify(v.PayloadHash, s)));
        Assert.True(allSignaturesValid);
    }

    /// <summary>Формальные схемы запуска и отчёта отклоняют произвольные статусы, уверенность и пустые пояснения.</summary>
    [Fact]
    public void RunAndReportContentSchemasAreFormal()
    {
        var catalog = ObjectTypeCatalog.CreateDefault();
        var address = new Address(Guid.NewGuid(), 1);
        var now = DateTimeOffset.UtcNow;
        var authors = ImmutableArray.Create(new AuthorRecord("did:test:a", SignatureRoles.Author, now, 1, "signature"));
        var policy = PolicyDocument.Create(new Dictionary<string, bool>
        {
            [Rights.View] = true, [Rights.Use] = true, [Rights.Derive] = false, [Rights.Supplement] = false
        }, "did:test:a", new PolicyOrigin("author_default"), now);
        var signature = new SignatureRecord("did:test:a", SignatureRoles.Author, now,
            LocalSignatureService.AlgorithmName, "did:test:a", SignatureSchemes.Did, new string('a', 64), "AAAA", true);
        var evidence = new EvidenceRecord("Фрагмент", address, "Материал", "document", "did:test:a", authors, signature);
        var answer = new ReportQuestionAnswer(address, 0, "Вопрос?", authors, ReportStatuses.Answered, 0.5,
            "Пояснение к уверенности.", "Ответ.", [evidence]);
        var report = new ReportContent(address, address, "Исследование", "did:test:a", [answer]);
        Assert.Empty(FoundationContent.Validate(ObjectTypes.Report, FoundationContent.ToElement(report), catalog));

        Assert.NotEmpty(FoundationContent.Validate(ObjectTypes.Report,
            FoundationContent.ToElement(report with { Answers = [answer with { Status = "arbitrary" }] }), catalog));
        Assert.NotEmpty(FoundationContent.Validate(ObjectTypes.Report,
            FoundationContent.ToElement(report with { Answers = [answer with { Confidence = 1.2 }] }), catalog));
        Assert.NotEmpty(FoundationContent.Validate(ObjectTypes.Report,
            FoundationContent.ToElement(report with { Answers = [answer with { ConfidenceExplanation = " " }] }), catalog));
        Assert.NotEmpty(FoundationContent.Validate(ObjectTypes.Report,
            FoundationContent.ToElement(report with { Answers = [answer with { Answer = "" }] }), catalog));

        var material = new RunMaterialSnapshot(address, "Материал", "document", authors, policy, new string('b', 64));
        var question = new RunQuestionSnapshot(address, 0, "Вопрос?", authors, policy, [material]);
        var run = new RunContent(address, "Исследование", authors, policy, [question], "did:test:a",
            RunStates.Succeeded, now, now, null, address);
        Assert.Empty(FoundationContent.Validate(ObjectTypes.Run, FoundationContent.ToElement(run), catalog));
        Assert.NotEmpty(FoundationContent.Validate(ObjectTypes.Run,
            FoundationContent.ToElement(run with { State = RunStates.Failed, Failure = null }), catalog));
        Assert.NotEmpty(FoundationContent.Validate(ObjectTypes.Run,
            FoundationContent.ToElement(run with { Report = null }), catalog));
        Assert.NotEmpty(FoundationContent.Validate(ObjectTypes.Run,
            FoundationContent.ToElement(run with { Questions = [question with { Materials = [] }] }), catalog));
    }

    /// <summary>Сбой исполнителя сохраняет подписанный запуск без отчёта, предыдущий отчёт остаётся доступен.</summary>
    [Fact]
    public void RunnerFailureCreatesFailedRunWithoutReport()
    {
        using var world = new TestWorld(runner: new ThrowingRunner());
        var service = world.Service;
        var (_, _, research) = ReadyResearch(world, world.A, "Сбой");
        var outcome = service.RunResearch(world.A, research.Key);
        Assert.Null(outcome.Report);
        Assert.Equal(RunStates.Failed, outcome.Run.Content.GetProperty("state").GetString());
        Assert.Contains("ошибк", outcome.Run.Content.GetProperty("failure").GetString(), StringComparison.OrdinalIgnoreCase);
        var history = service.ListRuns(world.A, research.Key.Id);
        Assert.Single(history.Items);
        Assert.Null(history.Items[0].Report);
    }

    private sealed class ThrowingRunner : IResearchRunner
    {
        public RunnerResult Execute(IReadOnlyList<RunnerQuestion> questions, CancellationToken ct = default) =>
            throw new InvalidOperationException("Сбой исполнителя");
    }
}

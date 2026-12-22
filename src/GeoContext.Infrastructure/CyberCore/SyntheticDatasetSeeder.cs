using System.Security.Cryptography;
using System.Text.Json;

namespace GeoContext;

/// <summary>Создаёт синтетический набор исследований с контрагентами, политиками, геослоями, запусками и отчётами.</summary>
public sealed class SyntheticDatasetSeeder : ISyntheticDatasetSeeder
{
    private readonly IFoundationStore store;
    private readonly IObjectSignatureService signatures;
    private readonly IObjectTypeCatalog catalog;
    private readonly IResearchRunner runner;

    /// <summary>Создаёт наполнитель поверх хранилища и сервиса подписи.</summary>
    /// <param name="store">Хранилище.</param>
    /// <param name="signatures">Основной сервис подписи для DID сеанса.</param>
    /// <param name="catalog">Реестр видов.</param>
    /// <param name="runner">Исполнитель запуска.</param>
    public SyntheticDatasetSeeder(IFoundationStore store, IObjectSignatureService signatures,
        IObjectTypeCatalog catalog, IResearchRunner runner)
    {
        this.store = store;
        this.signatures = signatures;
        this.catalog = catalog;
        this.runner = runner;
    }

    /// <inheritdoc/>
    public SeedResult Ensure(string agentDid)
    {
        var marker = "synthetic:" + agentDid;
        if (store.GetMetadata(marker) != null)
            return new SeedResult(true, [], 0, 0, 0);
        var before = store.ReadObjects().Length;
        using var keyB = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var keyC = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var didB = Viewer.Did(keyB);
        var didC = Viewer.Did(keyC);
        var activeSigner = new CompositeSignatureService(signatures, new Dictionary<string, ECDsa>
        {
            [didB] = keyB,
            [didC] = keyC
        });
        var service = new FoundationService(store, activeSigner, catalog, runner);
        service.AddCounterparty(agentDid, didB);
        service.AddCounterparty(agentDid, didC);

        // Исследование текущего агента с геослоем и документом.
        var geo = service.CreateMaterial(agentDid, new MaterialInput("geojson", "Прибрежная охранная зона (синтетика)",
            "application/geo+json", "Схематичная охранная зона 50 метров.", GeoJson(50)));
        var document = service.CreateMaterial(agentDid, new MaterialInput("document", "Регламент охранной зоны (синтетика)",
            "text/plain", "Синтетический регламент: охранная зона составляет 50 метров от береговой линии."));
        var started = service.StartResearch(agentDid, new StartResearchInput("empty", "Синтетическое исследование: охранная зона"));
        var question = started.Question!;
        question = service.UpdateQuestion(agentDid, question.Key,
            new UpdateQuestionInput("Какая ширина охранной зоны установлена у прибрежного участка?"), question.Etag);
        question = service.AttachMaterial(agentDid, question.Key, new AttachMaterialInput(geo.Key), question.Etag);
        question = service.AttachMaterial(agentDid, question.Key, new AttachMaterialInput(document.Key), question.Etag);
        var research = service.UpdateResearch(agentDid, started.Research.Key,
            new UpdateResearchInput(Questions: [question.Key]), started.Research.Etag);
        var added = service.AddQuestionToResearch(agentDid, research.Key,
            new AddQuestionInput("Какие объекты попадают в охранную зону на схеме?", [geo.Key]), research.Etag);
        research = added.Research;
        var outcomeA = service.RunResearch(agentDid, research.Key);
        service.CreateTemplateFromResearch(agentDid, research.Key, new CreateTemplateInput("Шаблон прибрежной зоны"));

        // Исследование контрагента B: доступно для чтения, использования и создания производных.
        var policyShared = new PolicySpec(new Dictionary<string, bool>
        {
            [Rights.View] = true, [Rights.Use] = true, [Rights.Derive] = true, [Rights.Supplement] = false
        });
        var geoB = service.CreateMaterial(didB, new MaterialInput("geojson", "Зоны затопления контрагента (синтетика)",
            "application/geo+json", "Схематичная зона затопления.", GeoJson(25), Policy: policyShared));
        var docB = service.CreateMaterial(didB, new MaterialInput("document", "Наблюдения контрагента (синтетика)",
            "text/plain", "Синтетические наблюдения: уровень реки поднялся на 25 сантиметров.", Policy: policyShared));
        var startedB = service.StartResearch(didB, new StartResearchInput("empty",
            "Наблюдения контрагента за рекой", Policy: policyShared));
        var questionB = startedB.Question!;
        questionB = service.UpdateQuestion(didB, questionB.Key,
            new UpdateQuestionInput("На сколько поднялся уровень реки по наблюдениям?"), questionB.Etag);
        questionB = service.AttachMaterial(didB, questionB.Key, new AttachMaterialInput(docB.Key), questionB.Etag);
        questionB = service.AttachMaterial(didB, questionB.Key, new AttachMaterialInput(geoB.Key), questionB.Etag);
        var researchB = service.UpdateResearch(didB, startedB.Research.Key,
            new UpdateResearchInput(Questions: [questionB.Key]), startedB.Research.Etag);
        var outcomeB = service.RunResearch(didB, researchB.Key);

        // Утверждение по результатам двух исследований с разными политиками.
        service.CreateStatement(agentDid, new CreateStatementInput(
            "Синтетическое утверждение: охранная зона и наблюдения за рекой",
            "Охранная зона прибрежного участка составляет 50 метров; по наблюдениям контрагента уровень реки поднялся на 25 сантиметров.",
            [
                new StatementResultInput(outcomeA.Report!.Key, question.Key, outcomeA.Run.Key, research.Key),
                new StatementResultInput(outcomeB.Report!.Key, questionB.Key, outcomeB.Run.Key, researchB.Key)
            ]));

        // Скрытое исследование контрагента C: факт существования не раскрывается.
        var hiddenPolicy = new PolicySpec(new Dictionary<string, bool>
        {
            [Rights.View] = false, [Rights.Use] = false, [Rights.Derive] = false, [Rights.Supplement] = false
        });
        var hiddenMaterial = service.CreateMaterial(didC, new MaterialInput("document", "Закрытая справка контрагента",
            "text/plain", "Синтетический закрытый документ.", Policy: hiddenPolicy));
        var startedC = service.StartResearch(didC, new StartResearchInput("empty",
            "Скрытое исследование контрагента", Policy: hiddenPolicy));
        var questionC = service.UpdateQuestion(didC, startedC.Question!.Key,
            new UpdateQuestionInput("Закрытый вопрос контрагента?"), startedC.Question!.Etag);
        questionC = service.AttachMaterial(didC, questionC.Key, new AttachMaterialInput(hiddenMaterial.Key), questionC.Etag);
        var researchC = service.UpdateResearch(didC, startedC.Research.Key,
            new UpdateResearchInput(Questions: [questionC.Key]), startedC.Research.Etag);
        service.RunResearch(didC, researchC.Key);

        var after = store.ReadObjects();
        var addedObjects = after.Length - before;
        var runs = after.Count(v => v.Type == ObjectTypes.Run);
        var reports = after.Count(v => v.Type == ObjectTypes.Report);
        var statements = after.Count(v => v.Type == ObjectTypes.Statement);
        store.SetMetadata(marker, DateTimeOffset.UtcNow.ToString("O"));
        return new SeedResult(false, [agentDid, didB, didC], addedObjects, runs, reports, statements);
    }

    private static JsonElement GeoJson(double buffer)
    {
        var element = new
        {
            type = "FeatureCollection",
            features = new[]
            {
                new
                {
                    type = "Feature",
                    properties = new { synthetic = true },
                    geometry = new
                    {
                        type = "Polygon",
                        coordinates = new[]
                        {
                            new[]
                            {
                                new[] { 30.0, 60.0 },
                                new[] { 30.0 + buffer / 10000, 60.0 },
                                new[] { 30.0 + buffer / 10000, 60.0 + buffer / 10000 },
                                new[] { 30.0, 60.0 + buffer / 10000 },
                                new[] { 30.0, 60.0 }
                            }
                        }
                    }
                }
            }
        };
        return JsonSerializer.SerializeToElement(element, FoundationJson.Options);
    }
}

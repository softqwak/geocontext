using System.Collections.Immutable;

namespace GeoContext;

public sealed partial class FoundationService
{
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
            if (item == null || item.Id == Guid.Empty || !item.Version.IsValid)
                throw FoundationException.Validation("Некорректная ссылка на утверждение-контекст.");
            if (!seen.Add(item.Id))
                throw FoundationException.Validation("Утверждение может входить в вопрос только одной версией.");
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
            resultAddress.Id == Guid.Empty || !resultAddress.Version.IsValid || questionAddress.Id == Guid.Empty ||
            !questionAddress.Version.IsValid)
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
        var seen = new HashSet<(Guid Result, VersionId ResultVersion, Guid Question, VersionId QuestionVersion)>();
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
            version = MakeNextVersion(current, content, ObjectLinks.Extract(ObjectTypes.Statement, content), did,
                SignatureRoles.Editor, now);
        }
        else
        {
            var policy = ResolvePolicyForNew(did, input.Policy, null, null, "inherited", now);
            var key = new Address(Guid.NewGuid(), VersionId.New());
            version = MakeSignedVersion(key, ObjectTypes.Statement, did, content, policy, [], null, null,
                ObjectLinks.Extract(ObjectTypes.Statement, content), did, SignatureRoles.Author, now);
        }
        store.Append(version);
        return ToView(version, Access(did));
    }
}

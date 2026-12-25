using System.Collections.Immutable;

namespace GeoContext;

public sealed partial class FoundationService
{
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
        if (researchContent.Questions.Count != 1) errors["questions"] = "single_question_required";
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
        var runAddress = new Address(runId, VersionId.New());
        var reportAddress = new Address(reportId, VersionId.New());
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
                null, ObjectLinks.Extract(ObjectTypes.Run, runContentElement), did, SignatureRoles.Author, now);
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
        var runLinks = ObjectLinks.Extract(ObjectTypes.Run, runElement);
        var reportLinks = ObjectLinks.Extract(ObjectTypes.Report, reportElement);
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
}

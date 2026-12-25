using System.Collections.Immutable;

namespace GeoContext;

public sealed partial class FoundationService
{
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
        var researchVersions = store.FindById(researchId)
            .Where(v => v.Type == ObjectTypes.Research && access.CanView(v)).ToArray();
        if (researchVersions.Length == 0) throw FoundationException.NotFound();
        var current = VersionHistory.Latest(researchVersions);
        var currentContent = FoundationContent.Parse<ResearchContent>(current.Content);
        var runs = store.ReadObjects().Where(v => v.Type == ObjectTypes.Run)
            .Select(v => (Version: v, Content: FoundationContent.Parse<RunContent>(v.Content)))
            .Where(x => x.Content.Research.Id == researchId && access.CanView(x.Version))
            .OrderByDescending(x => x.Content.StartedAt).ThenByDescending(x => x.Version.Key.Id)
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
}

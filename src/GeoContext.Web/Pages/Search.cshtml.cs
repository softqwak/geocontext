using GeoContext;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Поиск по доступным исследованиям, материалам и документам без записи версий.</summary>
internal sealed class SearchModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Поисковый запрос.</summary>
    public string Query { get; private set; } = "";
    /// <summary>Найденные информационные объекты.</summary>
    public IReadOnlyList<ObjectView> Objects { get; private set; } = [];
    /// <summary>Найденные документы.</summary>
    public IReadOnlyList<DocumentView> Documents { get; private set; } = [];
    /// <summary>Найденные сохранённые запуски.</summary>
    public IReadOnlyList<UiRunItem> Runs { get; private set; } = [];

    /// <summary>Выполняет чтение с фильтром доступа, не создавая синтетический набор.</summary>
    public void OnGet(string? q)
    {
        LoadSession();
        Query = q?.Trim() ?? "";
        if (!IsAuthenticated || Query.Length == 0) return;
        Objects = Foundation.Search(Ticket!.Subject, Query, null, "accessible", null, 50, ensureSeed: false).Items;
        Documents = VisibleDocuments()
            .Where(doc => doc.Revision.Text.Contains(Query, StringComparison.OrdinalIgnoreCase))
            .Take(50).ToArray();
        Runs = RecentRagRuns(200)
            .Where(run => run.Question.Contains(Query, StringComparison.OrdinalIgnoreCase) ||
                          (run.Answer?.Contains(Query, StringComparison.OrdinalIgnoreCase) ?? false))
            .Take(50).ToArray();
    }
}

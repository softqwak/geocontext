using GeoContext;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Список доступных исследований и сохранённых результатов.</summary>
internal sealed class ResearchListModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Доступные исследования.</summary>
    public IReadOnlyList<ObjectView> ResearchItems { get; private set; } = [];
    /// <summary>Сохранённые RAG-запуски.</summary>
    public IReadOnlyList<UiRunItem> Runs { get; private set; } = [];

    /// <summary>Загружает доступные объекты без создания новых версий.</summary>
    public void OnGet()
    {
        LoadSession();
        if (!IsAuthenticated) return;
        ResearchItems = VisibleResearch(100);
        Runs = RecentRagRuns(50);
    }
}

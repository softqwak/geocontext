using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Главная страница встроенного интерфейса с быстрым вопросом и последними результатами.</summary>
internal sealed class IndexModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Последние доступные исследования.</summary>
    public IReadOnlyList<ObjectView> ResearchItems { get; private set; } = [];
    /// <summary>Последние RAG-результаты.</summary>
    public IReadOnlyList<UiRunItem> Runs { get; private set; } = [];
    /// <summary>Документы для вопроса.</summary>
    public IReadOnlyList<DocumentView> Documents { get; private set; } = [];
    /// <summary>Агенты, настроенные для входа.</summary>
    public IReadOnlyList<AgentHint> Agents { get; private set; } = [];

    /// <summary>Загружает обзор без создания серверных версий либо отдаёт публичную витрину.</summary>
    public IActionResult OnGet()
    {
        if (Deployment.Public)
        {
            var landing = new Uri(Deployment.ViewerV2 ? Deployment.LandingOrigin : Deployment.Origin).Host;
            if (!Deployment.ViewerV2 || string.Equals(Request.Host.Host, landing, StringComparison.OrdinalIgnoreCase))
                return Content(PublicPage.Html(ServiceDid), "text/html; charset=utf-8");
        }
        LoadSession();
        Agents = Directory.LoginAgents();
        if (!IsAuthenticated) return Page();
        ResearchItems = VisibleResearch(8);
        Runs = RecentRagRuns(6);
        Documents = VisibleDocuments();
        return Page();
    }
}

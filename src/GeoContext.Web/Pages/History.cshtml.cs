using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>История входов и выходов текущего владельца.</summary>
internal sealed class HistoryModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Последние события входа и выхода.</summary>
    public IReadOnlyList<ActivityItem> Items { get; private set; } = [];

    /// <summary>Загружает историю текущей сессии.</summary>
    public IActionResult OnGet()
    {
        if (!LoadSession()) return Redirect("/auth/login");
        var audit = HttpContext.RequestServices.GetService<AuditStore>();
        if (audit != null)
        {
            try { Items = audit.History(Ticket!); }
            catch (Exception) { Items = []; }
        }
        return Page();
    }
}

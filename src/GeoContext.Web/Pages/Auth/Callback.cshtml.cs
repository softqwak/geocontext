using GeoContext;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Страница возврата от агента: проверяет утверждение и устанавливает cookie сессии.</summary>
internal sealed class CallbackModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Показывает страницу обмена утверждения на сессию.</summary>
    public void OnGet()
    {
    }
}

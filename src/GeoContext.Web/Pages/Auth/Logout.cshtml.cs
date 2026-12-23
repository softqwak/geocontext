using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Завершение текущей сессии из встроенного интерфейса.</summary>
internal sealed class LogoutModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Отзывает текущую сессию и возвращает на главную страницу.</summary>
    public IActionResult OnPost()
    {
        var journal = HttpContext.RequestServices.GetRequiredService<Journal>();
        ViewerEndpoints.Logout(HttpContext, Db, journal);
        return Redirect("/");
    }
}

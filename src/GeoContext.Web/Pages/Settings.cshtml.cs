using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Сведения о текущей сессии и узле.</summary>
internal sealed class SettingsModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Время окончания сессии.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Показывает настройки только при активной сессии.</summary>
    public IActionResult OnGet()
    {
        if (!LoadSession()) return Redirect("/auth/login");
        ExpiresAt = DateTimeOffset.FromUnixTimeSeconds(Ticket!.Expires);
        return Page();
    }
}

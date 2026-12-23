using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Страница входа через настроенного или указанного агента Cybercore.</summary>
internal sealed class LoginModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Настроенные и добавленные агенты для подсказки.</summary>
    public IReadOnlyList<AgentHint> Agents { get; private set; } = [];
    /// <summary>Текст ошибки предыдущей попытки.</summary>
    public string? Message { get; private set; }
    /// <summary>Введённый адрес агента.</summary>
    public string Entered { get; private set; } = "";

    /// <summary>Показывает варианты входа; активную сессию возвращает в кабинет.</summary>
    public IActionResult OnGet(string? error)
    {
        if (LoadSession()) return Redirect("/");
        Agents = Directory.LoginAgents();
        Entered = Request.Query["agent"].ToString();
        Message = error == "expired" ? "Сессия истекла. Войдите снова." : Request.Query["error"].ToString();
        if (string.IsNullOrWhiteSpace(Message)) Message = null;
        return Page();
    }
}

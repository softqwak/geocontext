using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Страница версии документа с доступом к оригиналу.</summary>
internal sealed class DocumentDetailModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Версия документа и состояние индексации.</summary>
    public DocumentView? Document { get; private set; }

    /// <summary>Читает документ владельца по точному адресу.</summary>
    public IActionResult OnGet(Guid id, int version)
    {
        if (!LoadSession()) return Redirect("/auth/login");
        Document = Knowledge.GetDocument(Ticket!, new Address(id, version));
        return Document is null ? NotFound() : Page();
    }
}

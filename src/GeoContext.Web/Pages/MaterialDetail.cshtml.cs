using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Страница версии материала информационного объекта.</summary>
internal sealed class MaterialDetailModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Версия материала.</summary>
    public ObjectView? Material { get; private set; }
    /// <summary>Содержимое материала.</summary>
    public MaterialContent? MaterialBody { get; private set; }
    /// <summary>Текст GeoJSON без форматирования.</summary>
    public string? GeoJson { get; private set; }

    /// <summary>Читает материал с проверкой прав через общий сервис.</summary>
    public IActionResult OnGet(Guid id, VersionId version)
    {
        if (!LoadSession()) return Redirect("/auth/login");
        try
        {
            Material = Foundation.GetTyped(Ticket!.Subject, ObjectTypes.Material, new Address(id, version));
        }
        catch (FoundationException ex)
        {
            return StatusCode(ex.Status);
        }
        MaterialBody = FoundationContent.Parse<MaterialContent>(Material.Content);
        if (MaterialBody.GeoJson is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } geo)
            GeoJson = RunDetailModel.Pretty(geo);
        return Page();
    }
}

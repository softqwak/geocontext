using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Библиотека документов с явной загрузкой новой версии.</summary>
internal sealed class DocumentsModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Документы владельца.</summary>
    public IReadOnlyList<DocumentView> Documents { get; private set; } = [];

    /// <summary>Показывает доступные документы.</summary>
    public void OnGet()
    {
        LoadSession();
        if (IsAuthenticated) Documents = VisibleDocuments();
    }

    /// <summary>Явно загружает файл как новую версию документа.</summary>
    public async Task<IActionResult> OnPostUploadAsync(CancellationToken ct)
    {
        if (!LoadSession()) return Redirect("/auth/login");
        if (!Request.HasFormContentType)
        {
            Error = "Ожидается загрузка файла.";
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            Documents = VisibleDocuments();
            return Page();
        }
        try
        {
            var form = await Request.ReadFormAsync(ct);
            var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
            if (file is null)
            {
                Error = "Выберите файл.";
                Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
                Documents = VisibleDocuments();
                return Page();
            }
            await using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            Knowledge.Upload(Ticket!, file.FileName, file.ContentType, buffer.ToArray());
            return Redirect("/documents");
        }
        catch (KnowledgeException ex)
        {
            Error = ex.Message;
            Response.StatusCode = ex.Status;
        }
        catch (InvalidDataException)
        {
            Error = "Некорректная форма загрузки.";
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        }
        catch (BadHttpRequestException)
        {
            Error = "Файл превышает допустимый размер.";
            Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
        }
        Documents = VisibleDocuments();
        return Page();
    }
}

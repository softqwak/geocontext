using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Обработчик явной отправки простого вопроса по документу.</summary>
internal sealed class AskModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Документы для выбора.</summary>
    public IReadOnlyList<DocumentView> Documents { get; private set; } = [];
    /// <summary>Ранее сохранённые результаты, остающиеся доступными при сбое RAG.</summary>
    public IReadOnlyList<UiRunItem> RecentRuns { get; private set; } = [];
    /// <summary>Введённый вопрос.</summary>
    public string Question { get; private set; } = "";
    /// <summary>Выбранный адрес документа.</summary>
    public string DocumentSelection { get; private set; } = "";
    /// <summary>Выбранный режим.</summary>
    public string Mode { get; private set; } = "fast";
    /// <summary>Число фрагментов.</summary>
    public int TopK { get; private set; } = 6;
    /// <summary>Сохранённый сбойный запуск, если RAG не ответил.</summary>
    public Address? FailedRun { get; private set; }

    /// <summary>Перенаправляет на главную форму.</summary>
    public IActionResult OnGet() => Redirect("/");

    /// <summary>Явно запускает вопрос по выбранному документу; до отправки формы версии не создаются.</summary>
    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!LoadSession()) return Redirect("/auth/login");
        var form = Request.Form;
        Question = form["question"].ToString().Trim();
        DocumentSelection = form["document"].ToString().Trim();
        Mode = form["mode"].ToString().Trim();
        if (Mode is not ("fast" or "quality" or "russian")) Mode = "fast";
        TopK = int.TryParse(form["topK"], out var parsedTopK) ? Math.Clamp(parsedTopK, 1, 50) : 6;
        LoadOptions();
        if (!RagSettings.Enabled)
        {
            Error = "Смысловой поиск (RAG) отключён или недоступен. Ранее сохранённые результаты остаются доступны.";
            Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return Page();
        }
        if (string.IsNullOrWhiteSpace(Question))
        {
            Error = "Укажите вопрос.";
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return Page();
        }
        Address? document = null;
        if (TryParseAddress(DocumentSelection, out var parsed))
            document = parsed;
        else if (Guid.TryParse(form["documentId"], out var docId) &&
                 int.TryParse(form["documentVersion"], out var docVersion) && docId != Guid.Empty && docVersion > 0)
            document = new Address(docId, docVersion);
        if (document is null && Documents.Count == 1) document = Documents[0].Revision.Key;
        if (document is null)
        {
            Error = "Выберите доступный документ.";
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return Page();
        }
        try
        {
            var report = await Knowledge.RunDocumentAsync(Ticket!,
                new DocumentRunProposal(document.Value, Question, Mode, TopK), ct);
            if (!string.IsNullOrWhiteSpace(report.Failure))
            {
                FailedRun = report.Run;
                Error = "RAG недоступен: " + report.Failure;
                RecentRuns = RecentRagRuns(20);
                return Page();
            }
            return Redirect($"/runs/{report.Run.Id}/{report.Run.Version}");
        }
        catch (KnowledgeException ex)
        {
            Error = ex.Message;
            Response.StatusCode = ex.Status;
            RecentRuns = RecentRagRuns(20);
            return Page();
        }
        catch (FoundationException ex)
        {
            Error = ex.Message;
            Response.StatusCode = ex.Status;
            RecentRuns = RecentRagRuns(20);
            return Page();
        }
    }

    private void LoadOptions()
    {
        Documents = VisibleDocuments();
        RecentRuns = RecentRagRuns(20);
    }
}

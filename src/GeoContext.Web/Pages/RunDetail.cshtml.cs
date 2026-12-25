using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Страница результата RAG-запуска или запуска исследования по точному адресу.</summary>
internal sealed class RunDetailModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Сохранённый RAG-отчёт.</summary>
    public RagReport? Rag { get; private set; }
    /// <summary>Сохранённый подписанный отчёт исследования.</summary>
    public UiReportView? FoundationReport { get; private set; }
    /// <summary>Снимок запуска исследования.</summary>
    public RunContent? Run { get; private set; }
    /// <summary>Исходный вопрос запуска.</summary>
    public string Title { get; private set; } = "Результат";
    /// <summary>Параметры RAG-запуска в читаемом JSON.</summary>
    public string Parameters { get; private set; } = "";
    /// <summary>Адрес сохранённого запуска.</summary>
    public Address RunKey { get; private set; }

    /// <summary>Открывает RAG-результат либо запуск сервисной основы без перезаписи истории.</summary>
    public IActionResult OnGet(Guid id, VersionId version)
    {
        if (!LoadSession()) return Redirect("/auth/login");
        var address = new Address(id, version);
        RunKey = address;
        var rag = version.IsUuid ? null : Knowledge.GetReport(Ticket!, address);
        if (rag != null)
        {
            Rag = rag;
            Title = rag.Question;
            Parameters = Pretty(rag.Parameters);
            return Page();
        }
        ObjectView runView;
        try
        {
            runView = Foundation.GetTyped(Ticket!.Subject, ObjectTypes.Run, address);
        }
        catch (FoundationException ex)
        {
            return StatusCode(ex.Status);
        }
        Run = FoundationContent.Parse<RunContent>(runView.Content);
        Title = string.IsNullOrWhiteSpace(Run.ResearchTitle) ? "Запуск исследования" : Run.ResearchTitle;
        if (Run.Report is Address reportAddress)
        {
            try
            {
                var response = Foundation.GetReport(Ticket.Subject, reportAddress);
                var content = FoundationContent.Parse<ReportContent>(response.Report.Content);
                FoundationReport = new UiReportView(response, content, Run);
            }
            catch (FoundationException) { }
        }
        return Page();
    }

    /// <summary>Форматирует JSON параметров, не раскрывая секретов.</summary>
    internal static string Pretty(JsonElement element)
    {
        try
        {
            return JsonSerializer.Serialize(element, ReportDetailModel.JsonOptions);
        }
        catch (JsonException)
        {
            return element.GetRawText();
        }
    }

    /// <summary>Извлекает Guid документа из идентификатора RAG вида doc:&lt;guid&gt;.</summary>
    public static Guid DocumentGuid(string docId)
    {
        var raw = docId.StartsWith("doc:", StringComparison.Ordinal) ? docId[4..] : docId;
        return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
    }
}

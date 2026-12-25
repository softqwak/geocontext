using System.Text.Encodings.Web;
using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Представление подписанного отчёта для страниц результата.</summary>
/// <param name="Response">Отчёт и сводка.</param>
/// <param name="Content">Разобранное содержимое отчёта.</param>
/// <param name="Run">Снимок запуска, если доступен.</param>
internal sealed record UiReportView(ReportResponse Response, ReportContent Content, RunContent? Run);

/// <summary>Страница подписанного отчёта исследования по точному адресу версии.</summary>
internal sealed class ReportDetailModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Отчёт для отображения.</summary>
    public UiReportView? Report { get; private set; }
    /// <summary>Отформатированные параметры запуска.</summary>
    public string Parameters { get; private set; } = "";
    /// <summary>Обмен с моделью для параметров запуска.</summary>
    public string ModelExchange { get; private set; } = "";

    /// <summary>Читает отчёт с проверкой прав через общий сервис.</summary>
    public IActionResult OnGet(Guid id, VersionId version)
    {
        if (!LoadSession()) return Redirect("/auth/login");
        ReportResponse response;
        try
        {
            response = Foundation.GetReport(Ticket!.Subject, new Address(id, version));
        }
        catch (FoundationException ex)
        {
            return StatusCode(ex.Status);
        }
        var content = FoundationContent.Parse<ReportContent>(response.Report.Content);
        RunContent? runContent = null;
        try
        {
            var run = Foundation.GetTyped(Ticket.Subject, ObjectTypes.Run, content.Run);
            runContent = FoundationContent.Parse<RunContent>(run.Content);
        }
        catch (FoundationException) { }
        Report = new UiReportView(response, content, runContent);
        if (runContent != null)
        {
            Parameters = JsonSerializer.Serialize(new
            {
                run = content.Run,
                state = runContent.State,
                startedAt = runContent.StartedAt,
                completedAt = runContent.CompletedAt,
                executorDid = runContent.ExecutorDid,
                research = content.Research
            }, JsonOptions);
        }
        var model = content.Answers.Select(a => a.Model).FirstOrDefault(m => m != null);
        if (model != null)
            ModelExchange = JsonSerializer.Serialize(model, JsonOptions);
        return Page();
    }

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
}

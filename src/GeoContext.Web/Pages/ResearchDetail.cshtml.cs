using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Страница точной версии исследования с вопросами, материалами и историей запусков.</summary>
internal sealed class ResearchDetailModel(Store db, Deployment deployment, FoundationService foundation,
    KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    : UiPageModel(db, deployment, foundation, knowledge, research, directory, ragSettings)
{
    /// <summary>Версия исследования.</summary>
    public ObjectView? ResearchView { get; private set; }
    /// <summary>Название исследования.</summary>
    public string Title { get; private set; } = "";
    /// <summary>Вопросы и доступные материалы.</summary>
    public IReadOnlyList<UiQuestionItem> Questions { get; private set; } = [];
    /// <summary>История запусков.</summary>
    public IReadOnlyList<RunHistoryItem> Runs { get; private set; } = [];
    /// <summary>Дополнительные поля исследования.</summary>
    public string? AdditionalFields { get; private set; }

    /// <summary>Читает исследование по точному адресу версии.</summary>
    public IActionResult OnGet(Guid id, VersionId version)
    {
        if (!LoadSession()) return Redirect("/auth/login");
        try
        {
            ResearchView = Foundation.GetTyped(Ticket!.Subject, ObjectTypes.Research, new Address(id, version));
        }
        catch (FoundationException ex)
        {
            return StatusCode(ex.Status);
        }
        var content = FoundationContent.Parse<ResearchContent>(ResearchView.Content);
        Title = content.Title;
        if (content.AdditionalFields is { Count: > 0 })
            AdditionalFields = JsonSerializer.Serialize(content.AdditionalFields,
                new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true });
        var questions = new List<UiQuestionItem>();
        foreach (var address in content.Questions)
        {
            ObjectView question;
            try
            {
                question = Foundation.GetTyped(Ticket.Subject, ObjectTypes.Question, address);
            }
            catch (FoundationException)
            {
                continue;
            }
            var questionContent = FoundationContent.Parse<QuestionContent>(question.Content);
            var materials = new List<ObjectView>();
            foreach (var material in questionContent.Materials)
            {
                try
                {
                    materials.Add(Foundation.GetTyped(Ticket.Subject, ObjectTypes.Material, material));
                }
                catch (FoundationException) { }
            }
            questions.Add(new UiQuestionItem(question, questionContent.Text, materials,
                questionContent.Statements ?? []));
        }
        Questions = questions;
        try { Runs = Foundation.ListRuns(Ticket.Subject, id, null, 20).Items; }
        catch (FoundationException) { Runs = []; }
        return Page();
    }
}

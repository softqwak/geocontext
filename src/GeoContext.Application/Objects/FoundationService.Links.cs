using System.Collections.Immutable;
using System.Text.Json;

namespace GeoContext;

public sealed partial class FoundationService
{
    private (JsonElement Content, ImmutableArray<Address> Links) PrepareQuestion(FoundationAccess access,
        QuestionContent question, IReadOnlyDictionary<Address, Address>? clonedMaterials = null)
    {
        var materials = new List<Address>();
        foreach (var address in question.Materials)
        {
            // Копии уже проверены на derive и будут записаны в той же транзакции.
            if (clonedMaterials != null)
                materials.Add(clonedMaterials[address]);
            else
            {
                access.RequireUse(access.Require(address, ObjectTypes.Material));
                materials.Add(address);
            }
        }
        var content = FoundationContent.ToElement(question with
        {
            Materials = materials,
            Statements = question.Statements == null ? null : ResolveStatementContexts(access, question.Statements)
        });
        ValidateContentOrThrow(ObjectTypes.Question, content);
        return (content, ObjectLinks.Extract(ObjectTypes.Question, content));
    }

    private (JsonElement Content, ImmutableArray<Address> Links) PrepareObject(FoundationAccess access,
        string type, JsonElement content)
    {
        ValidateContentOrThrow(type, content);
        switch (type)
        {
            case ObjectTypes.Research:
                var research = FoundationContent.Parse<ResearchContent>(content);
                if (research.Questions.Select(x => x.Id).Distinct().Count() != research.Questions.Count)
                    throw FoundationException.Validation("Вопрос может входить в исследование только одной версией.");
                foreach (var question in research.Questions)
                    access.RequireUse(access.Require(question, ObjectTypes.Question));
                break;
            case ObjectTypes.Question:
                return PrepareQuestion(access, FoundationContent.Parse<QuestionContent>(content));
            case ObjectTypes.Template:
                var template = FoundationContent.Parse<TemplateContent>(content);
                if (template.Questions.Select(x => x.Id).Distinct().Count() != template.Questions.Count)
                    throw FoundationException.Validation("Вопрос может входить в шаблон только одной версией.");
                foreach (var question in template.Questions)
                    access.RequireUse(access.Require(question, ObjectTypes.Question));
                break;
            case ObjectTypes.Material:
                break;
            default:
                break;
        }
        return (content, ObjectLinks.Extract(type, content));
    }
}

using System.Collections.Immutable;
using System.Text.Json;

namespace GeoContext;

/// <summary>Прямые ссылки из содержимого подписываемого объекта.</summary>
internal static class ObjectLinks
{
    internal static ImmutableArray<Address> Extract(string type, JsonElement content)
    {
        IEnumerable<Address> links = type switch
        {
            ObjectTypes.Research => FoundationContent.Parse<ResearchContent>(content).Questions,
            ObjectTypes.Question => QuestionLinks(FoundationContent.Parse<QuestionContent>(content)),
            ObjectTypes.Template => FoundationContent.Parse<TemplateContent>(content).Questions,
            ObjectTypes.Material => [],
            ObjectTypes.Run => RunLinks(FoundationContent.Parse<RunContent>(content)),
            ObjectTypes.Report => ReportLinks(FoundationContent.Parse<ReportContent>(content)),
            ObjectTypes.Statement => StatementLinks(FoundationContent.Parse<StatementContent>(content)),
            _ => []
        };
        return [.. links.Distinct()];
    }

    private static IEnumerable<Address> QuestionLinks(QuestionContent question)
    {
        foreach (var material in question.Materials) yield return material;
        if (question.Statements == null) yield break;
        foreach (var statement in question.Statements)
            yield return new Address(statement.Id, statement.Version);
    }

    private static IEnumerable<Address> RunLinks(RunContent run)
    {
        yield return run.Research;
        foreach (var question in run.Questions)
        {
            yield return question.Question;
            foreach (var material in question.Materials) yield return material.Material;
            if (question.Statements == null) continue;
            foreach (var statement in question.Statements)
                yield return new Address(statement.Id, statement.Version);
        }
        if (run.Report is { } report) yield return report;
    }

    private static IEnumerable<Address> StatementLinks(StatementContent statement)
    {
        foreach (var source in statement.Results)
        {
            yield return new Address(source.Research.Id, source.Research.Version);
            yield return new Address(source.Question.Id, source.Question.Version);
            yield return new Address(source.Run.Id, source.Run.Version);
            yield return new Address(source.Result.Id, source.Result.Version);
            foreach (var evidence in source.Evidence) yield return evidence.Material;
        }
    }

    private static IEnumerable<Address> ReportLinks(ReportContent report)
    {
        yield return report.Run;
        yield return report.Research;
        foreach (var answer in report.Answers)
        {
            yield return answer.Question;
            foreach (var evidence in answer.Evidence) yield return evidence.Material;
        }
    }
}

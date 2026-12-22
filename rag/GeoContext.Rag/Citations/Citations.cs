using System.Text.RegularExpressions;

namespace GeoContext.Rag;

/// <summary>Цитата ответа.</summary>
public sealed class Citation
{
    /// <summary>Номер [n].</summary>
    public int N { get; set; }
    /// <summary>Идентификатор чанка.</summary>
    public string ChunkId { get; set; } = "";
    /// <summary>Документ и версия.</summary>
    public CitationDoc Doc { get; set; } = new();
    /// <summary>Источник.</summary>
    public string Source { get; set; } = "";
    /// <summary>Заголовок.</summary>
    public string Title { get; set; } = "";
    /// <summary>Раздел.</summary>
    public string Section { get; set; } = "";
    /// <summary>Страница.</summary>
    public int? Page { get; set; }
    /// <summary>Логит реранкера.</summary>
    public double? RerankScore { get; set; }
}

/// <summary>Документ в цитате.</summary>
public sealed class CitationDoc
{
    /// <summary>Идентификатор документа.</summary>
    public string Id { get; set; } = "";
    /// <summary>Номер версии.</summary>
    public int Version { get; set; }
}

/// <summary>Проверка цитат и разбор ссылок [n].</summary>
public static partial class Citations
{
    /// <summary>Ответ об отсутствии сведений.</summary>
    public const string NoAnswer = FakeLlm.NoAnswer;

    [GeneratedRegex(@"\[(\d+)\]")]
    private static partial Regex Ref();

    /// <summary>Уникальные номера ссылок в порядке появления.</summary>
    public static List<int> ReferencedNumbers(string answer)
    {
        var seen = new List<int>();
        foreach (Match match in Ref().Matches(answer ?? ""))
        {
            var number = int.Parse(match.Groups[1].Value);
            if (!seen.Contains(number)) seen.Add(number);
        }
        return seen;
    }

    /// <summary>Строит цитаты только для реально упомянутых источников.</summary>
    public static List<Citation> ForAnswer(string answer, IReadOnlyList<SourceMeta> sources)
    {
        var byNumber = sources.Select((source, index) => (Number: index + 1, Source: source))
            .ToDictionary(x => x.Number, x => x.Source);
        var result = new List<Citation>();
        foreach (var number in ReferencedNumbers(answer))
        {
            if (!byNumber.TryGetValue(number, out var source)) continue;
            result.Add(new Citation
            {
                N = number, ChunkId = source.ChunkId,
                Doc = new CitationDoc { Id = source.Doc.Id, Version = source.Doc.Version },
                Source = source.Source, Title = source.Title, Section = source.Section,
                Page = source.Page, RerankScore = source.RerankScore
            });
        }
        return result;
    }

    /// <summary>Адрес версии из цитаты.</summary>
    public static string DocAddress(Citation citation) => $"{citation.Doc.Id}/{citation.Doc.Version}";

    /// <summary>Проверяет до сохранения: каждый [n] имеет цитату, каждая цитата — из области поиска.</summary>
    public static (bool Valid, string Error) Validate(string answer, IReadOnlyList<Citation> citations,
        IReadOnlyCollection<string> allowedDocs)
    {
        if (string.IsNullOrWhiteSpace(answer)) return (false, "Пустой ответ");
        var numbers = citations.Select(c => c.N).ToHashSet();
        foreach (var number in ReferencedNumbers(answer))
            if (!numbers.Contains(number)) return (false, $"Ссылка [{number}] не имеет цитаты");
        foreach (var citation in citations)
        {
            if (!allowedDocs.Contains(DocAddress(citation)))
                return (false, "Цитата указывает на документ вне области поиска");
            if (string.IsNullOrEmpty(citation.ChunkId) || string.IsNullOrEmpty(citation.Doc.Id))
                return (false, "Некорректная цитата");
        }
        return (true, "");
    }
}

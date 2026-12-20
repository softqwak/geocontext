using Xunit;

namespace GeoContext;

/// <summary>Инварианты документа как информационного объекта и цитат результата.</summary>
public class DocumentModelTests
{
    /// <summary>Документ требует SHA-256, MIME и происхождение; новая редакция продолжает прежнюю.</summary>
    [Fact]
    public void DocumentVersionsAndValidation()
    {
        var history = new List<Revision>();
        Revision Add(Proposal proposal)
        {
            var rows = new Notebook("a", history).Prepare(proposal);
            history.AddRange(rows);
            return rows[0];
        }
        var sha = new string('a', 64);
        Proposal Doc(string text, Address? previous = null) => new("document", text, Previous: previous, Sha256: sha,
            Mime: "text/markdown", Size: 10, Origin: "upload");
        var first = Add(Doc("a.md"));
        Assert.Equal(Kind.Document, first.Kind);
        Assert.Equal("text/markdown", first.Document!.Mime);
        Assert.Throws<ResearchException>(() => Add(new("document", "bad.md", Sha256: "short", Mime: "text/plain", Size: 1, Origin: "u")));
        Assert.Throws<ResearchException>(() => Add(new("document", "bad.md", Sha256: sha, Mime: "", Size: 1, Origin: "u")));
        var second = Add(Doc("a.md", first.Key));
        Assert.Equal(first.Key.Id, second.Key.Id);
        Assert.Equal(2, second.Key.Version);
        Assert.Equal(first.Key, second.Previous);

        // Документ включается в контекст и виден в раскрытом составе запуска.
        var context = Add(new("context", "К", [second.Key]));
        var problem = Add(new("problem", "Вопрос?"));
        var run = Add(new("run", "Ответ", Question: new(problem.Key, context.Key), Method: "rag", MethodVersion: "1",
            Citations: [new Citation(1, "c1", $"doc:{second.Key.Id}", 2, "a.md", "a", "", null, 0.5)]));
        Assert.Equal(second.Key, Assert.Single(run.Execution!.Inputs));
        var result = history[^1];
        Assert.Single(result.Citations);
        Assert.Throws<ResearchException>(() => Add(new("data", "Нельзя", Citations: [new Citation(1, "c", "doc:x", 1, "", "", "", null, null)])));
    }

    /// <summary>Атомарная запись запуска и результата с цитатами сохраняется в снимке.</summary>
    [Fact]
    public void RunWithCitationsRoundTripsJson()
    {
        var history = new List<Revision>();
        var context = new Notebook("a", history).Prepare(new("context", "К"))[0];
        history.Add(context);
        var problem = new Notebook("a", history).Prepare(new("problem", "Вопрос?"))[0];
        history.Add(problem);
        var rows = new Notebook("a", history).Prepare(new("run", "Ответ [1].", Question: new(problem.Key, context.Key),
            Method: "rag", MethodVersion: "1", Parameters: "{}",
            Citations: [new Citation(1, "chunk", "doc:x", 1, "f.md", "T", "S", 2, 1.5)]));
        var json = System.Text.Json.JsonSerializer.Serialize(rows);
        var restored = System.Text.Json.JsonSerializer.Deserialize<Revision[]>(json)!;
        Assert.Single(restored.Last().Citations);
        Assert.Equal(1.5, restored.Last().Citations[0].RerankScore);
    }
}

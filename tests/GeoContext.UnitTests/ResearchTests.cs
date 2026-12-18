using Xunit;

namespace GeoContext;

/// <summary>Проверки инвариантов на истории одного владельца.</summary>
public class ResearchTests
{
    private readonly List<Revision> history = [];
    private Revision Add(Proposal proposal)
    {
        var rows = new Notebook("a", history).Prepare(proposal);
        history.AddRange(rows);
        return rows[0];
    }

    private Address Context(params Address[] links) => Add(new("context", "К", links)).Key;
    private Question Ask(Address context) => new(Add(new("problem", "Т")).Key, context);
    private static Proposal Run(Question q) => new("run", "Недостаточно данных", Question: q,
        Method: "Вручную", MethodVersion: "1", Parameters: "А");

    /// <summary>Даже старая версия того же контекста не может стать его потомком.</summary>
    [Fact]
    public void ContextVersions()
    {
        var data = Add(new("data", "X")).Key;
        var a = Context(data);
        var b = Context(a);
        Assert.Throws<ResearchException>(() => Add(new("context", "К", [a], a)));
        Assert.Throws<ResearchException>(() => Add(new("context", "К", [b], a)));
        var q = Ask(Context(a, b));
        var run = Add(Run(q));
        var next = Add(new("context", "К", [], a));
        Assert.Equal(2, next.Key.Version);
        Assert.Equal(3, run.Execution!.Inputs.Length);
        Assert.Contains(data, run.Execution.Inputs);
        Assert.NotEqual(q, q with { Context = next.Key });
        Assert.Throws<ResearchException>(() => Context(new Address(data.Id, 2)));
    }

    /// <summary>Сбой, содержательный отрицательный ответ и повторный запуск различаются.</summary>
    [Fact]
    public void Outcomes()
    {
        var p = Run(Ask(Context()));
        var failed = Add(p with { Text = null, Failure = "Сбой чтения" });
        Assert.Null(failed.Execution!.Result);
        Assert.Equal("Сбой чтения", failed.Execution.Failure);
        Assert.Throws<ResearchException>(() => Add(p with { Failure = "Сбой" }));
        var first = Add(p);
        var second = Add(p);
        Assert.Equal(first.Question, second.Question);
        Assert.NotEqual(first.Key, second.Key);
        Assert.NotEqual(first.Execution!.Result, second.Execution!.Result);
        var key = first.Execution.Result!.Value;
        Assert.Throws<ResearchException>(() => Add(new("data", "Замена", Previous: key)));
        var partial = new Notebook("a", history.Where(x => x.Key != key));
        Assert.Null(partial.Find(key));
        Assert.NotNull(partial.Find(second.Execution.Result!.Value));
        Assert.Equal(key, partial.Find(first.Key)!.Execution!.Result);
    }

    /// <summary>Основания связывают разные исследования и допускают дальнейшую проверку.</summary>
    [Fact]
    public void Grounds()
    {
        var p = Run(Ask(Context()));
        var x = Add(p).Execution!.Result!.Value;
        var y = Add(Run(Ask(Context(x)))).Execution!.Result!.Value;
        Assert.Throws<ResearchException>(() => Add(new("claim", "Нет")));
        Assert.Throws<ResearchException>(() => Add(new("claim", "Нет", [p.Question!.Problem])));
        var claim = Add(new("claim", "Да", [x, y]));
        Assert.Equal(2, claim.Links.Length);
        Assert.Throws<ResearchException>(() => Add(new("claim", "Нет", [claim.Key], claim.Key)));
        var check = Add(Run(Ask(Context(claim.Key))) with { Links = [x, y] });
        Assert.Equal(check.Key, history.Last().ProducedBy);
        Assert.Equal("claim", history.Last().Kind);
        Assert.Contains(claim.Key, check.Execution!.Inputs);
    }

    /// <summary>Общий потомок разрешён, потеря прежнего состава и циклы запрещены.</summary>
    [Fact]
    public void Composition()
    {
        var q = Ask(Context());
        var first = Add(Run(q)).Key;
        var second = Add(Run(Ask(Context()))).Key;
        Proposal Group(params Address[] children) => new("group", "Общая цель", children, Question: q);
        Assert.Throws<ResearchException>(() => Add(Group()));
        Assert.Throws<ResearchException>(() => Add(Group(q.Context)));
        var a = Add(Group(first)).Key;
        var b = Add(Group(a, first)).Key;
        Assert.Throws<ResearchException>(() => Add(Group(first, a) with { Previous = a }));
        Assert.Throws<ResearchException>(() => Add(Group(first, b) with { Previous = a }));
        Assert.Throws<ResearchException>(() => Add(Group(second) with { Previous = a }));
        var expanded = Add(Group(first, second) with { Previous = a });
        Assert.Equal(a.Id, expanded.Key.Id);
        Assert.Equal(2, expanded.Links.Length);
        Assert.Null(expanded.Execution);
    }
}

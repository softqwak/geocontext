using System.Collections.Immutable;

namespace GeoContext;

/// <summary>Точный адрес состояния информационного объекта.</summary>
public readonly record struct Address(Guid Id, int Version);

/// <summary>Виды объектов и формы исследования. Результат определяется происхождением.</summary>
public static class Kind
{
    /// <summary>Обычный информационный объект.</summary>
    public const string Data = "data";
    /// <summary>Формулировка задачи.</summary>
    public const string Problem = "problem";
    /// <summary>Именованный набор материалов.</summary>
    public const string Context = "context";
    /// <summary>Элементарное исследование.</summary>
    public const string Run = "run";
    /// <summary>Составное исследование.</summary>
    public const string Group = "group";
    /// <summary>Суждение с основаниями.</summary>
    public const string Claim = "claim";
}

/// <summary>Вопрос определяется именно парой версий.</summary>
public record Question(Address Problem, Address Context);

/// <summary>Событие запуска с раскрытым составом контекста и одним из двух исходов.</summary>
public record Execution(string Method, string MethodVersion, string Parameters,
    ImmutableArray<Address> Inputs, Address? Result, string? Failure);

/// <summary>Снимок. У контекста и группы ссылки задают состав, у суждения — основания.</summary>
public record Revision(Address Key, string Owner, DateTimeOffset Created, string Kind, string Text,
    ImmutableArray<Address> Links, Address? Previous = null, Question? Question = null,
    Execution? Execution = null, Address? ProducedBy = null)
{
    /// <summary>Единственный режим локального стенда.</summary>
    public string Access => "owner";
    /// <summary>Стенд сохраняет версии без автоматической очистки.</summary>
    public string Storage => "local";
    /// <summary>Версия входит в предустановленный учебный набор.</summary>
    public bool Example { get; init; }
    /// <summary>Код учебного набора. У исходного примера с парком код отсутствует.</summary>
    public string? Lesson { get; init; }
}

/// <summary>Запрос на новую версию. Для запуска текст задаёт ответ, ссылки — основания ответа-суждения.</summary>
public record Proposal(string Kind, string? Text = null, Address[]? Links = null,
    Address? Previous = null, Question? Question = null, string? Method = null,
    string? MethodVersion = null, string? Parameters = null, string? Failure = null);

/// <summary>Нарушение правил исследования или недоступная ссылка.</summary>
public sealed class ResearchException(string message) : Exception(message);

/// <summary>Доступная история одного принципала. Проверяет новые версии до их совместной записи.</summary>
public sealed class Notebook(string owner, IEnumerable<Revision> history)
{
    private readonly Dictionary<Address, Revision> items = history.Where(x => x.Owner == owner).ToDictionary(x => x.Key);

    /// <summary>Возвращает только запрошенную версию либо null при недоступности.</summary>
    public Revision? Find(Address key) => items.GetValueOrDefault(key);

    /// <summary>Учебный набор уже создан для этого владельца.</summary>
    public bool HasExample => items.Values.Any(row => row.Example);

    /// <summary>Проверяет наличие конкретного учебного набора.</summary>
    public bool HasLesson(string? lesson) => items.Values.Any(row => row.Example && row.Lesson == lesson);

    private Revision Require(Address key) => Find(key) ?? throw new ResearchException("Версия недоступна.");

    private static void Check(bool valid)
    {
        if (!valid) throw new ResearchException("Проверьте вид объекта, состав и условия запуска.");
    }

    // Обходим только включение. Повторный путь к общей вершине допустим.
    private ImmutableArray<Address> Expand(IEnumerable<Address> roots, string kind, Guid forbidden)
    {
        var pending = new Stack<Address>(roots);
        var seen = new HashSet<Address>();
        while (pending.TryPop(out var key))
        {
            if (!seen.Add(key)) continue;
            var item = Require(key);
            Check(key.Id != forbidden);
            if (kind == Kind.Group) Check(item.Kind is Kind.Group or Kind.Run);
            if (item.Kind == kind)
                foreach (var child in item.Links) pending.Push(child);
        }
        return [.. seen];
    }

    /// <summary>Готовит атомарное добавление объекта или пары исследование–результат.</summary>
    /// <exception cref="ResearchException">Недопустимый запрос.</exception>
    public Revision[] Prepare(Proposal p)
    {
        var previous = p.Previous is Address address ? Require(address) : null;
        if (previous != null)
        {
            Check(previous.Kind == p.Kind && previous.ProducedBy == null && p.Kind != Kind.Run);
            Check(!items.ContainsKey(previous.Key with { Version = previous.Key.Version + 1 }));
        }
        var key = previous == null ? new Address(Guid.NewGuid(), 1)
            : previous.Key with { Version = previous.Key.Version + 1 };
        ImmutableArray<Address> links = [.. (p.Links ?? []).Distinct()];
        var text = p.Text?.Trim() ?? "";
        var now = DateTimeOffset.UtcNow;
        var item = new Revision(key, owner, now, p.Kind, text, links, p.Previous, p.Question);
        if (p.Kind != Kind.Run)
            Check(text.Length > 0 && p.Method == null && p.MethodVersion == null && p.Parameters == null && p.Failure == null);
        Check((p.Kind is Kind.Run or Kind.Group) == (p.Question != null));
        if (p.Question is { } q)
            Check(Require(q.Problem).Kind == Kind.Problem && Require(q.Context).Kind == Kind.Context);

        switch (p.Kind)
        {
            case Kind.Data or Kind.Problem:
                Check(links.IsEmpty);
                break;
            case Kind.Context:
                Expand(links, Kind.Context, key.Id);
                break;
            case Kind.Group:
                Check(!links.IsEmpty);
                Expand(links, Kind.Group, key.Id);
                if (previous != null)
                    Check(previous.Question!.Problem == p.Question!.Problem && previous.Links.All(links.Contains));
                break;
            case Kind.Claim:
                Check(!links.IsEmpty);
                ValidateGrounds(links, key.Id);
                break;
            case Kind.Run:
                Check(!string.IsNullOrWhiteSpace(p.Method) && !string.IsNullOrWhiteSpace(p.MethodVersion));
                var inputs = Expand(Require(p.Question!.Context).Links, Kind.Context, p.Question.Context.Id);
                Revision? result = null;
                if (p.Failure == null)
                {
                    Check(text.Length > 0);
                    var output = new Address(Guid.NewGuid(), 1);
                    ValidateGrounds(links, output.Id);
                    result = new(output, owner, now, links.IsEmpty ? Kind.Data : Kind.Claim, text, links, ProducedBy: key);
                }
                else Check(!string.IsNullOrWhiteSpace(p.Failure) && text.Length == 0 && links.IsEmpty);
                var run = item with
                {
                    Text = Require(p.Question.Problem).Text,
                    Links = [],
                    Execution = new(p.Method!, p.MethodVersion!, p.Parameters ?? "", inputs, result?.Key, p.Failure)
                };
                return result == null ? [run] : [run, result];
            default:
                throw new ResearchException("Неизвестный вид объекта.");
        }
        return [item];
    }

    private void ValidateGrounds(IEnumerable<Address> links, Guid id)
    {
        foreach (var link in links)
            Check(link.Id != id && Require(link).ProducedBy != null);
    }
}

namespace GeoContext;

/// <summary>Хранилище локальных версий с сериализацией конкурирующих записей.</summary>
public interface IResearchStore
{
    /// <summary>Выбирает только версии владельца.</summary>
    Revision[] Read(string owner);

    /// <summary>Под одной транзакцией читает историю, проверяет и добавляет версии.</summary>
    Revision[] Append(string owner, Func<Notebook, Revision[]> prepare);
}

/// <summary>Операции рабочего пространства от имени проверенной сессии.</summary>
public sealed class ResearchService(IResearchStore store)
{
    /// <summary>Перечисляет историю владельца.</summary>
    public Revision[] List(Ticket session) => store.Read(session.Subject);

    /// <summary>Читает версию без замены её более поздней.</summary>
    public Revision? Get(Ticket session, Address key) => new Notebook(session.Subject, List(session)).Find(key);

    /// <summary>Сохраняет новые версии вместе с происхождением.</summary>
    public Revision[] Create(Ticket session, Proposal proposal) =>
        store.Append(session.Subject, book => book.Prepare(proposal));

    /// <summary>Открывает кабинет, добавляя учебный набор один раз для каждого владельца.</summary>
    public Revision[] Workspace(Ticket session)
    {
        var rows = List(session);
        if (rows.Any(row => row.Example)) return rows;
        store.Append(session.Subject, book => book.HasExample ? [] : Example(session.Subject));
        return List(session);
    }

    private static Revision[] Example(string owner)
    {
        var rows = new List<Revision>();
        Address Add(Proposal proposal)
        {
            rows.AddRange(new Notebook(owner, rows).Prepare(proposal));
            return rows[^1].Key;
        }

        var path = Add(new("data", "План парка «Сосны» · учебные данные. Дорожка вдоль берега идёт от отметки 20 м до 80 м."));
        var work = Add(new("data", "План ремонта · учебные данные. С 10 по 12 июня закрыт отрезок берега от 65 м до 95 м."));
        var context = Add(new("context", "Парк «Сосны» · планы прогулки и ремонта", [path, work]));
        var problem = Add(new("problem", "Какую часть дорожки нужно обойти 11 июня?"));
        var result = Add(new("run", "Общая часть от 65 до 80 м. Длина перекрытия 80 − 65 = 15 м.",
            Question: new(problem, context), Method: "Учебный пример · ручное сравнение интервалов",
            MethodVersion: "1", Parameters: "11 июня, единое начало отсчёта вдоль берега"));
        Add(new("claim", "Парк «Сосны» · 11 июня последние 15 м дорожки закрыты на ремонт.", [result]));
        return rows.Select(row => row with { Example = true }).ToArray();
    }
}

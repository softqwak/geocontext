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
}

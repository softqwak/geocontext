namespace GeoContext;

/// <summary>Хранилище локальных версий документов и RAG-контекстов. Оставлено для модуля RAG.</summary>
public interface IResearchStore
{
    /// <summary>Выбирает только версии владельца.</summary>
    /// <param name="owner">DID владельца.</param>
    /// <returns>Версии владельца.</returns>
    Revision[] Read(string owner);

    /// <summary>Под одной транзакцией читает историю, проверяет и добавляет версии.</summary>
    /// <param name="owner">DID владельца.</param>
    /// <param name="prepare">Подготовка новых версий.</param>
    /// <returns>Добавленные версии.</returns>
    Revision[] Append(string owner, Func<Notebook, Revision[]> prepare);
}

namespace GeoContext;

/// <summary>Выбор текущей версии с учётом преемственности и возможного расхождения часов.</summary>
internal static class VersionHistory
{
    internal static InformationObjectVersion Latest(IEnumerable<InformationObjectVersion> versions)
    {
        var rows = versions.ToArray();
        var previous = rows.Where(v => v.Previous.HasValue).Select(v => v.Previous!.Value).ToHashSet();
        return rows.Where(v => !previous.Contains(v.Key))
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.KnownAt).First();
    }

    internal static Address Next(IFoundationStore store, Address current)
    {
        if (store.FindById(current.Id).Any(v => v.Previous == current))
            throw FoundationException.Conflict("Версия объекта уже существует.", "version_conflict");
        return new Address(current.Id, VersionId.New());
    }
}

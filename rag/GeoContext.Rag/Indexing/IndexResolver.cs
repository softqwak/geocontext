using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace GeoContext.Rag;

/// <summary>Результат разрешения области владельца в коллекцию.</summary>
/// <param name="Collection">Имя коллекции.</param>
/// <param name="OwnerKey">Ключ владельца.</param>
public sealed record ResolvedIndex(string Collection, string OwnerKey)
{
    /// <summary>Фильтр с обязательным владельцем и, при необходимости, списком версий.</summary>
    public IndexFilter Filter(string[]? docAddresses = null) => new() { OwnerKey = OwnerKey, DocAddresses = docAddresses };
}

/// <summary>Стратегии хранения владельцев shared и per_owner.</summary>
public sealed class IndexResolver
{
    private readonly string strategy;
    private readonly string prefix;
    private readonly string indexVersion;

    /// <summary>Создаёт резолвер с проверкой стратегии.</summary>
    public IndexResolver(string strategy, string prefix, string indexVersion)
    {
        if (strategy is not ("shared" or "per_owner")) throw new ArgumentException($"Неизвестная стратегия хранения: {strategy}");
        this.strategy = strategy;
        this.prefix = prefix;
        this.indexVersion = indexVersion;
    }

    /// <summary>Вычисляет коллекцию по ключу владельца.</summary>
    public ResolvedIndex Resolve(string ownerKey)
    {
        if (strategy == "shared") return new ResolvedIndex($"{prefix}_{indexVersion}", ownerKey);
        var digest = TextUtil.Sha256(Encoding.UTF8.GetBytes(ownerKey))[..16];
        return new ResolvedIndex($"{prefix}_{indexVersion}_{digest}", ownerKey);
    }
}

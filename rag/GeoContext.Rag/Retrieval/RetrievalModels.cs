namespace GeoContext.Rag;

/// <summary>Метаданные версии документа в запросе индексации.</summary>
public sealed class DocMeta
{
    /// <summary>Адрес версии doc:&lt;id&gt;/&lt;version&gt;.</summary>
    public string Address { get; set; } = "";
    /// <summary>Идентификатор документа.</summary>
    public string DocId { get; set; } = "";
    /// <summary>Номер версии.</summary>
    public int Version { get; set; }
    /// <summary>Имя источника.</summary>
    public string Source { get; set; } = "";
    /// <summary>Заголовок.</summary>
    public string Title { get; set; } = "";
    /// <summary>MIME-тип.</summary>
    public string Mime { get; set; } = "";
    /// <summary>Язык.</summary>
    public string Lang { get; set; } = "ru";
    /// <summary>SHA-256 содержимого.</summary>
    public string Sha256 { get; set; } = "";
}

/// <summary>Фильтры поиска по метаданным.</summary>
public sealed class SearchFilters
{
    /// <summary>Языки.</summary>
    public string[]? Lang { get; set; }
    /// <summary>Источники.</summary>
    public string[]? Source { get; set; }
    /// <summary>Заголовки.</summary>
    public string[]? Title { get; set; }
    /// <summary>MIME-типы.</summary>
    public string[]? Mime { get; set; }
}

/// <summary>Найденный фрагмент для HTTP-ответа.</summary>
public sealed class SearchHit
{
    /// <summary>Идентификатор чанка.</summary>
    public string ChunkId { get; set; } = "";
    /// <summary>Документ и версия.</summary>
    public HitDoc Doc { get; set; } = new();
    /// <summary>Источник.</summary>
    public string Source { get; set; } = "";
    /// <summary>Заголовок.</summary>
    public string Title { get; set; } = "";
    /// <summary>Раздел.</summary>
    public string Section { get; set; } = "";
    /// <summary>Страница.</summary>
    public int? Page { get; set; }
    /// <summary>Хеш содержимого.</summary>
    public string ContentHash { get; set; } = "";
    /// <summary>Dense-оценка.</summary>
    public double? DenseScore { get; set; }
    /// <summary>Логит реранкера или null.</summary>
    public double? RerankScore { get; set; }
    /// <summary>Текст фрагмента.</summary>
    public string Text { get; set; } = "";
}

/// <summary>Ссылка на документ и версию.</summary>
public sealed class HitDoc
{
    /// <summary>Идентификатор документа.</summary>
    public string Id { get; set; } = "";
    /// <summary>Номер версии.</summary>
    public int Version { get; set; }
    /// <summary>Адрес версии.</summary>
    public string Address { get; set; } = "";
}

/// <summary>Ответ поиска.</summary>
public sealed class SearchResponse
{
    /// <summary>Фрагменты.</summary>
    public List<SearchHit> Hits { get; set; } = [];
    /// <summary>Тайминги этапов в мс.</summary>
    public Dictionary<string, long> LatencyMs { get; set; } = new();
    /// <summary>Версия индекса.</summary>
    public string IndexVersion { get; set; } = "";
    /// <summary>Использовался ли реранкер.</summary>
    public bool RerankerUsed { get; set; }
    /// <summary>Предупреждение о деградации.</summary>
    public string? Warning { get; set; }
}

/// <summary>Метаданные источника для потока и цитат.</summary>
public sealed class SourceMeta
{
    /// <summary>Идентификатор чанка.</summary>
    public string ChunkId { get; set; } = "";
    /// <summary>Документ.</summary>
    public HitDoc Doc { get; set; } = new();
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
    /// <summary>Текст фрагмента для проверки цитаты приложением.</summary>
    public string Text { get; set; } = "";
}

namespace GeoContext.Rag;

/// <summary>Использование токенов.</summary>
public sealed class UsageInfo
{
    /// <summary>Токены промпта.</summary>
    public int PromptTokens { get; set; }
    /// <summary>Токены ответа.</summary>
    public int CompletionTokens { get; set; }
    /// <summary>Всего токенов запроса и ответа.</summary>
    public int TotalTokens => PromptTokens + CompletionTokens;
}

/// <summary>Итог генерации по явно переданным источникам.</summary>
public sealed class GenerateResult
{
    /// <summary>Текст ответа модели.</summary>
    public string Answer { get; set; } = "";
    /// <summary>Цитаты, упомянутые в ответе.</summary>
    public List<Citation> Citations { get; set; } = [];
    /// <summary>Сообщения, отправленные модели.</summary>
    public List<ChatMessage> Messages { get; set; } = [];
    /// <summary>Режим генерации.</summary>
    public string Mode { get; set; } = "fast";
    /// <summary>Модель.</summary>
    public string Model { get; set; } = "";
    /// <summary>Фактический поставщик генерации.</summary>
    public string Provider { get; set; } = "none";
    /// <summary>Версия промпта.</summary>
    public string PromptVersion { get; set; } = "v1";
    /// <summary>Токены.</summary>
    public UsageInfo Usage { get; set; } = new();
    /// <summary>Тайминги.</summary>
    public Dictionary<string, long> LatencyMs { get; set; } = new();
}

/// <summary>Финальные поля ответа с цитатами.</summary>
public sealed class QueryDone
{
    /// <summary>Текст ответа.</summary>
    public string Answer { get; set; } = "";
    /// <summary>Цитаты.</summary>
    public List<Citation> Citations { get; set; } = [];
    /// <summary>Режим.</summary>
    public string Mode { get; set; } = "fast";
    /// <summary>Модель.</summary>
    public string Model { get; set; } = "";
    /// <summary>Фактический поставщик генерации или none при отсутствии источников.</summary>
    public string Provider { get; set; } = "none";
    /// <summary>Версия индекса.</summary>
    public string IndexVersion { get; set; } = "v1";
    /// <summary>Версия промпта.</summary>
    public string PromptVersion { get; set; } = "v1";
    /// <summary>Токены.</summary>
    public UsageInfo Usage { get; set; } = new();
    /// <summary>Тайминги.</summary>
    public Dictionary<string, long> LatencyMs { get; set; } = new();
}

/// <summary>Событие потока NDJSON.</summary>
public sealed class QueryEvent
{
    /// <summary>sources, token, done или error.</summary>
    public string Type { get; set; } = "";
    /// <summary>Источники.</summary>
    public List<SourceMeta>? Sources { get; set; }
    /// <summary>Токен.</summary>
    public string? Text { get; set; }
    /// <summary>Итог.</summary>
    public QueryDone? Done { get; set; }
    /// <summary>Код ошибки.</summary>
    public string? Code { get; set; }
    /// <summary>Сообщение ошибки.</summary>
    public string? Message { get; set; }
}

using System.Text.Json;

namespace GeoContext.Rag;

/// <summary>Корневая конфигурация сервиса RAG.</summary>
public sealed class RagConfig
{
    /// <summary>Параметры HTTP-сервиса и хранилища.</summary>
    public ServiceOptions Service { get; set; } = new();
    /// <summary>Стратегия хранения владельцев и префикс коллекции.</summary>
    public StorageOptions Storage { get; set; } = new();
    /// <summary>Выбор реальных или фейковых провайдеров.</summary>
    public ProviderOptions Providers { get; set; } = new();
    /// <summary>Параметры Ollama.</summary>
    public OllamaOptions Ollama { get; set; } = new();
    /// <summary>Параметры реранкера llama-server.</summary>
    public RerankerOptions Reranker { get; set; } = new();
    /// <summary>Параметры Qdrant.</summary>
    public QdrantOptions Qdrant { get; set; } = new();
    /// <summary>Параметры чанкинга.</summary>
    public ChunkingOptions Chunking { get; set; } = new();
    /// <summary>Параметры поиска и сборки контекста.</summary>
    public SearchOptions Search { get; set; } = new();
    /// <summary>Режимы генерации fast, quality, russian.</summary>
    public Dictionary<string, ModeOptions> Modes { get; set; } = ModeOptions.Defaults();
    /// <summary>Параметры генерации.</summary>
    public LlmOptions Llm { get; set; } = new();
    /// <summary>Параметры внешнего OpenAI-совместимого API.</summary>
    public OpenAiOptions OpenAi { get; set; } = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>Загружает конфигурацию из JSON-файла; без файла действуют значения по умолчанию.</summary>
    public static RagConfig Load(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return new RagConfig();
        var text = File.ReadAllText(path);
        var config = JsonSerializer.Deserialize<RagConfig>(text, Json) ?? new RagConfig();
        config.Modes = ModeOptions.MergeDefaults(config.Modes);
        return config;
    }

    /// <summary>Читает секрет HMAC только из файла или тестового поля конфигурации.</summary>
    public byte[] Secret()
    {
        if (!string.IsNullOrWhiteSpace(Service.TokenSecretFile))
            return File.ReadAllBytes(Service.TokenSecretFile).AsSpan().Trim("\r\n "u8).ToArray();
        if (!string.IsNullOrWhiteSpace(Service.TokenSecret))
            return System.Text.Encoding.UTF8.GetBytes(Service.TokenSecret);
        throw new InvalidOperationException("Не задан секрет scope-токена (service.token_secret_file)");
    }
}

/// <summary>Параметры процесса.</summary>
public sealed class ServiceOptions
{
    /// <summary>Адрес прослушивания.</summary>
    public string Host { get; set; } = "127.0.0.1";
    /// <summary>Порт.</summary>
    public int Port { get; set; } = 8000;
    /// <summary>Каталог производных данных и очереди.</summary>
    public string DataDir { get; set; } = "./rag-data";
    /// <summary>Корень смонтированного только для чтения тома оригиналов.</summary>
    public string OriginalsRoot { get; set; } = "./originals";
    /// <summary>Файл с секретом HMAC.</summary>
    public string TokenSecretFile { get; set; } = "";
    /// <summary>Тестовый секрет; в поставке не используется.</summary>
    public string TokenSecret { get; set; } = "";
    /// <summary>Срок действия scope-токена в секундах.</summary>
    public int TokenTtlSeconds { get; set; } = 60;
    /// <summary>Версия индекса и коллекции.</summary>
    public string IndexVersion { get; set; } = "v1";
    /// <summary>Каталог JSONL-журналов.</summary>
    public string LogDir { get; set; } = "./rag-data/logs";
    /// <summary>Ожидание освобождения GPU-блокировки запросом.</summary>
    public int QueryWaitSeconds { get; set; } = 5;
}

/// <summary>Стратегия хранения.</summary>
public sealed class StorageOptions
{
    /// <summary>shared или per_owner.</summary>
    public string Strategy { get; set; } = "shared";
    /// <summary>Префикс коллекции.</summary>
    public string CollectionPrefix { get; set; } = "rag_chunks";
}

/// <summary>Режим провайдеров.</summary>
public sealed class ProviderOptions
{
    /// <summary>fake, real или minimal (только генерация по явным источникам).</summary>
    public string Mode { get; set; } = "fake";
}

/// <summary>Параметры сервера эмбеддингов (Ollama или llama.cpp).</summary>
public sealed class OllamaOptions
{
    /// <summary>Базовый URL.</summary>
    public string Url { get; set; } = "http://127.0.0.1:11434";
    /// <summary>Протокол сервера: ollama (/api/embed) или openai (/v1/embeddings).</summary>
    public string Api { get; set; } = "ollama";
    /// <summary>Модель эмбеддингов.</summary>
    public string EmbedModel { get; set; } = "bge-m3";
    /// <summary>Размерность эмбеддингов.</summary>
    public int EmbedDim { get; set; } = 1024;
    /// <summary>Размер батча эмбеддингов.</summary>
    public int EmbedBatchSize { get; set; } = 16;
    /// <summary>Время удержания модели.</summary>
    public string KeepAlive { get; set; } = "2m";
    /// <summary>Источник модели: local или bundled.</summary>
    public string Source { get; set; } = "local";
}

/// <summary>Параметры реранкера.</summary>
public sealed class RerankerOptions
{
    /// <summary>Базовый URL llama-server.</summary>
    public string Url { get; set; } = "http://127.0.0.1:8081";
    /// <summary>Имя модели.</summary>
    public string Model { get; set; } = "bge-reranker-v2-m3";
    /// <summary>Источник модели: local или bundled.</summary>
    public string Source { get; set; } = "local";
    /// <summary>Таймаут запроса.</summary>
    public int TimeoutSec { get; set; } = 30;
    /// <summary>Порог по логиту.</summary>
    public double ScoreThreshold { get; set; } = -1.0;
    /// <summary>Число источников в промпте.</summary>
    public int TopN { get; set; } = 6;
    /// <summary>Кандидаты для GPU-режима.</summary>
    public int CandidatesGpu { get; set; } = 25;
    /// <summary>Кандидаты для CPU-режима.</summary>
    public int CandidatesCpu { get; set; } = 12;
}

/// <summary>Параметры Qdrant.</summary>
public sealed class QdrantOptions
{
    /// <summary>Базовый URL.</summary>
    public string Url { get; set; } = "http://127.0.0.1:6333";
    /// <summary>Лимит dense-поиска.</summary>
    public int DenseLimit { get; set; } = 30;
    /// <summary>Лимит sparse-поиска.</summary>
    public int SparseLimit { get; set; } = 30;
    /// <summary>Параметр RRF.</summary>
    public int RrfK { get; set; } = 60;
    /// <summary>Точность HNSW.</summary>
    public int HnswEf { get; set; } = 96;
    /// <summary>Лимит кандидатов после слияния.</summary>
    public int FusionLimit { get; set; } = 25;
    /// <summary>Таймаут запроса.</summary>
    public int TimeoutSec { get; set; } = 10;
}

/// <summary>Параметры чанкинга.</summary>
public sealed class ChunkingOptions
{
    /// <summary>Целевой размер чанка в токенах.</summary>
    public int TargetTokens { get; set; } = 450;
    /// <summary>Максимальный размер чанка.</summary>
    public int MaxTokens { get; set; } = 600;
    /// <summary>Минимальный размер чанка.</summary>
    public int MinTokens { get; set; } = 80;
    /// <summary>Перекрытие в процентах.</summary>
    public int OverlapPercent { get; set; } = 12;
}

/// <summary>Параметры поиска.</summary>
public sealed class SearchOptions
{
    /// <summary>Максимум чанков одного документа.</summary>
    public int MaxChunksPerDoc { get; set; } = 3;
    /// <summary>Бюджет контекста в токенах.</summary>
    public int MaxContextTokens { get; set; } = 2500;
    /// <summary>Максимум источников в ответе.</summary>
    public int MaxChunks { get; set; } = 6;
}

/// <summary>Параметры режима генерации.</summary>
public sealed class ModeOptions
{
    /// <summary>Модель Ollama.</summary>
    public string Model { get; set; } = "qwen3:4b";
    /// <summary>Отключение рассуждений для qwen3.</summary>
    public bool? Think { get; set; }
    /// <summary>Температура.</summary>
    public double Temperature { get; set; } = 0.2;
    /// <summary>Размер контекста.</summary>
    public int NumCtx { get; set; } = 4096;
    /// <summary>Число кандидатов для реранкера.</summary>
    public int RerankCandidates { get; set; } = 25;
    /// <summary>Top-p.</summary>
    public double? TopP { get; set; }
    /// <summary>Top-k.</summary>
    public int? TopK { get; set; }
    /// <summary>Presence penalty.</summary>
    public double? PresencePenalty { get; set; }

    /// <summary>Режимы по умолчанию из архитектуры.</summary>
    public static Dictionary<string, ModeOptions> Defaults() => new()
    {
        ["fast"] = new() { Model = "qwen3:4b", Think = false, Temperature = 0.3, NumCtx = 4096, RerankCandidates = 25 },
        ["quality"] = new() { Model = "qwen2.5:7b-instruct", Temperature = 0.2, NumCtx = 4096, RerankCandidates = 12 },
        ["russian"] = new()
        {
            Model = "t-lite-it-2.1", Temperature = 0.3, NumCtx = 4096, RerankCandidates = 12,
            TopP = 0.8, TopK = 20, PresencePenalty = 1.0
        }
    };

    /// <summary>Дополняет недостающие режимы значениями по умолчанию.</summary>
    public static Dictionary<string, ModeOptions> MergeDefaults(Dictionary<string, ModeOptions>? configured)
    {
        var result = Defaults();
        if (configured == null) return result;
        foreach (var (key, value) in configured) result[key] = value;
        return result;
    }
}

/// <summary>Параметры LLM.</summary>
public sealed class LlmOptions
{
    /// <summary>Максимум токенов ответа.</summary>
    public int MaxTokens { get; set; } = 600;
    /// <summary>Время удержания модели.</summary>
    public string KeepAlive { get; set; } = "2m";
    /// <summary>Таймаут генерации.</summary>
    public int TimeoutSec { get; set; } = 120;
    /// <summary>Версия промпта.</summary>
    public string PromptVersion { get; set; } = "v1";
}

/// <summary>Параметры внешнего OpenAI-совместимого API.</summary>
public sealed class OpenAiOptions
{
    /// <summary>Базовый URL API без завершающего слэша.</summary>
    public string BaseUrl { get; set; } = "https://api.openai.com/v1";
}

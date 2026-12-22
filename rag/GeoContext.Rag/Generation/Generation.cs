using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GeoContext.Rag;

/// <summary>Параметры вызова LLM, собранные из режима и конфигурации.</summary>
public sealed record LlmCallOptions
{
    /// <summary>Имя модели.</summary>
    public string Model { get; init; } = "qwen3:4b";
    /// <summary>Флаг think для qwen3.</summary>
    public bool? Think { get; init; }
    /// <summary>Температура.</summary>
    public double Temperature { get; init; } = 0.2;
    /// <summary>Размер контекста.</summary>
    public int NumCtx { get; init; } = 4096;
    /// <summary>Максимум новых токенов.</summary>
    public int MaxTokens { get; init; } = 600;
    /// <summary>Время удержания модели.</summary>
    public string KeepAlive { get; init; } = "2m";
    /// <summary>Top-p.</summary>
    public double? TopP { get; init; }
    /// <summary>Top-k.</summary>
    public int? TopK { get; init; }
    /// <summary>Presence penalty.</summary>
    public double? PresencePenalty { get; init; }
}

/// <summary>Провайдер генерации ответа.</summary>
public interface ILlm
{
    /// <summary>Потоковый вызов с сообщениями чата.</summary>
    IEnumerable<string> Stream(IReadOnlyList<ChatMessage> messages, LlmCallOptions options);
    /// <summary>Проверка доступности.</summary>
    bool Health();
}

/// <summary>Провайдер, сообщающий фактический расход токенов из потока ответа.</summary>
public interface IUsageReportingLlm
{
    /// <summary>Потоковый вызов с сообщением о расходе токенов, если провайдер его вернул.</summary>
    /// <param name="messages">Сообщения чата.</param>
    /// <param name="options">Параметры вызова.</param>
    /// <param name="onUsage">Обработчик фактического расхода токенов.</param>
    /// <returns>Части ответа.</returns>
    IEnumerable<string> StreamWithUsage(IReadOnlyList<ChatMessage> messages, LlmCallOptions options,
        Action<UsageInfo> onUsage);
}

/// <summary>Явный выбор поставщика и модели генерации для одного запроса.</summary>
/// <param name="Provider">Идентификатор поставщика: local или openai.</param>
/// <param name="Model">Модель или null для режима по умолчанию.</param>
/// <param name="ApiKey">API-ключ внешнего поставщика; не журналируется.</param>
public sealed record RagGenerationOptions(string? Provider, string? Model, string? ApiKey);

/// <summary>Сообщение чата LLM.</summary>
/// <param name="Role">Роль.</param>
/// <param name="Content">Текст.</param>
public sealed record ChatMessage(string Role, string Content);

/// <summary>Детерминированная фейковая LLM: цитирует первый источник.</summary>
public sealed class FakeLlm(string? answer = null) : ILlm
{
    /// <summary>Текст «ответа нет».</summary>
    public const string NoAnswer = "В предоставленных документах ответа нет.";

    /// <inheritdoc/>
    public IEnumerable<string> Stream(IReadOnlyList<ChatMessage> messages, LlmCallOptions options)
    {
        string text;
        if (answer != null) text = answer;
        else
        {
            var user = messages.LastOrDefault(m => m.Role == "user")?.Content ?? "";
            var match = Regex.Match(user, @"\[1\][^\n]*\n(.+)", RegexOptions.Singleline);
            if (!match.Success) text = NoAnswer;
            else
            {
                var snippet = match.Groups[1].Value.Trim().Split("\n\n")[0].Trim();
                if (snippet.Length > 160) snippet = snippet[..160].Trim();
                text = $"По документу: {snippet} [1].";
            }
        }
        for (var i = 0; i < text.Length; i += 8) yield return text.Substring(i, Math.Min(8, text.Length - i));
    }

    /// <inheritdoc/>
    public bool Health() => true;
}

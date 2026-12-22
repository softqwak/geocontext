using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GeoContext.Rag;

/// <summary>Реранкер пар вопрос–фрагмент.</summary>
public interface IReranker
{
    /// <summary>Возвращает индекс и логит релевантности.</summary>
    List<(int Index, double Score)> Rerank(string query, IReadOnlyList<string> documents, int topN);
    /// <summary>Проверка доступности.</summary>
    bool Health();
}

/// <summary>Фейковый лексический реранкер для тестов и режима без GPU.</summary>
public sealed class FakeReranker(bool enabled = true) : IReranker
{
    /// <inheritdoc/>
    public List<(int Index, double Score)> Rerank(string query, IReadOnlyList<string> documents, int topN)
    {
        if (!enabled) throw new RagException("service_unavailable", "Реранкер отключён", 503);
        var q = TextUtil.Tokenize(query).ToHashSet();
        var scored = new List<(int, double)>();
        for (var i = 0; i < documents.Count; i++)
        {
            var tokens = TextUtil.Tokenize(documents[i]);
            var matched = q.Count(word => tokens.Any(token => Similar(word, token)));
            var union = q.Count + Math.Max(0, tokens.Distinct().Count() - matched);
            var score = (matched / (double)(union == 0 ? 1 : union)) * 6.0 - 1.5;
            scored.Add((i, Math.Round(score, 4)));
        }
        return scored.OrderByDescending(x => x.Item2).ThenBy(x => x.Item1).Take(topN).ToList();
    }

    private static bool Similar(string left, string right) =>
        left == right || (left.Length >= 4 && right.Length >= 4 && left[..4] == right[..4]);

    /// <inheritdoc/>
    public bool Health() => enabled;
}

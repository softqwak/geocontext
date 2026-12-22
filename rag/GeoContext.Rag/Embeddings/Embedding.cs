using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GeoContext.Rag;

/// <summary>Провайдер плотных эмбеддингов.</summary>
public interface IEmbedder
{
    /// <summary>Размерность вектора.</summary>
    int Dim { get; }
    /// <summary>Считает векторы для текстов.</summary>
    float[][] Embed(IReadOnlyList<string> texts);
    /// <summary>Проверка доступности.</summary>
    bool Health();
}

/// <summary>Провайдер разреженных BM25-векторов.</summary>
public interface ISparseEncoder
{
    /// <summary>Возвращает индексы и веса терминов.</summary>
    (int[] Indices, float[] Values)[] Encode(IReadOnlyList<string> texts);
}

/// <summary>Детерминированные эмбеддинги на хешах слов и триграмм для тестов и разработки без GPU.</summary>
public sealed class FakeEmbedder(int dim = 64) : IEmbedder
{
    /// <inheritdoc/>
    public int Dim { get; } = dim;

    /// <inheritdoc/>
    public float[][] Embed(IReadOnlyList<string> texts)
    {
        var result = new float[texts.Count][];
        for (var i = 0; i < texts.Count; i++)
        {
            var vec = new double[Dim];
            foreach (var token in TextUtil.Tokenize(texts[i]))
            {
                foreach (var gram in Ngrams(token))
                {
                    var digest = SHA256.HashData(Encoding.UTF8.GetBytes(gram));
                    var index = (int)(BitConverter.ToUInt32(digest, 0) % (uint)Dim);
                    var sign = (digest[4] & 1) == 0 ? 1.0 : -1.0;
                    vec[index] += sign * (1.0 + 0.2 * gram.Length / 3.0);
                }
            }
            var norm = Math.Sqrt(vec.Sum(v => v * v)) is var n && n > 0 ? n : 1.0;
            result[i] = vec.Select(v => (float)(v / norm)).ToArray();
        }
        return result;
    }

    private static IEnumerable<string> Ngrams(string token) =>
        token.Length <= 3 ? [token] : [token, token[..3], token[^3..]];

    /// <inheritdoc/>
    public bool Health() => true;
}

/// <summary>Детерминированный BM25-подобный разреженный энкодер.</summary>
public sealed class HashBm25(int dimensions = 65536) : ISparseEncoder
{
    /// <inheritdoc/>
    public (int[] Indices, float[] Values)[] Encode(IReadOnlyList<string> texts)
    {
        var result = new List<(int[], float[])>();
        foreach (var text in texts)
        {
            var tokens = TextUtil.Tokenize(text);
            if (tokens.Count == 0) { result.Add(([], [])); continue; }
            var counts = tokens.GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            var weights = new Dictionary<int, double>();
            foreach (var (token, freq) in counts)
            {
                var digest = SHA256.HashData(Encoding.UTF8.GetBytes(token));
                var index = (int)(BitConverter.ToUInt32(digest, 0) % (uint)dimensions);
                double tf = freq * 2.5 / (freq + 1.5 * (0.25 + 0.75 * tokens.Count / (double)tokens.Count));
                var idf = Math.Log(1 + 1.0 / (1.0 + freq)) + 1.0;
                weights[index] = weights.GetValueOrDefault(index) + tf * idf;
            }
            var indices = weights.Keys.OrderBy(x => x).ToArray();
            result.Add((indices, indices.Select(i => (float)Math.Round(weights[i], 6)).ToArray()));
        }
        return result.ToArray();
    }
}

using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GeoContext.Rag;

/// <summary>Токенизация и оценка длины текста.</summary>
public static partial class TextUtil
{
    [GeneratedRegex(@"[\p{L}\p{N}_]+", RegexOptions.Compiled)]
    private static partial Regex WordRegex();

    /// <summary>Слова в нижнем регистре.</summary>
    public static List<string> Tokenize(string text)
    {
        var result = new List<string>();
        foreach (Match match in WordRegex().Matches(text ?? "")) result.Add(match.Value.ToLowerInvariant());
        return result;
    }

    /// <summary>Приблизительная оценка токенов: около 1.3 на слово.</summary>
    public static int EstimateTokens(string text) => Math.Max(1, (int)Math.Round(Tokenize(text).Count * 1.3));

    /// <summary>SHA-256 в нижнем регистре hex.</summary>
    public static string Sha256(ReadOnlySpan<byte> data) => Convert.ToHexStringLower(SHA256.HashData(data));
}

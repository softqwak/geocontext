using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace GeoContext.Rag;

/// <summary>Страница извлечённого текста.</summary>
/// <param name="Page">Номер страницы или null.</param>
/// <param name="Text">Текст.</param>
public sealed record PageText(int? Page, string Text);

/// <summary>Извлечение текста из поддерживаемых форматов без выхода в сеть.</summary>
public static partial class Extractor
{
    private static readonly Dictionary<string, string> MimeSuffix = new(StringComparer.OrdinalIgnoreCase)
    {
        ["text/plain"] = ".txt", ["text/markdown"] = ".md", ["text/x-markdown"] = ".md",
        ["text/html"] = ".html", ["application/xhtml+xml"] = ".html", ["application/pdf"] = ".pdf",
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"] = ".docx"
    };

    /// <summary>Возможные расширения поддерживаемых форматов.</summary>
    public static readonly string[] SupportedSuffixes = [".txt", ".md", ".markdown", ".html", ".htm", ".docx", ".pdf"];

    /// <summary>Извлекает страницы текста из оригинала; тип определяется по расширению или MIME.</summary>
    public static List<PageText> Extract(FileInfo file, string? mime = null)
    {
        var suffix = file.Extension.ToLowerInvariant();
        if (!SupportedSuffixes.Contains(suffix))
        {
            var cleanMime = (mime ?? "").Split(';')[0].Trim();
            suffix = MimeSuffix.GetValueOrDefault(cleanMime, "");
        }
        if (!SupportedSuffixes.Contains(suffix)) throw new RagException("validation_error", "Неподдерживаемый тип файла", 422);
        return suffix switch
        {
            ".pdf" => ExtractPdf(file),
            ".docx" => [new PageText(null, ExtractDocx(file))],
            ".html" or ".htm" => [new PageText(null, ExtractHtml(ReadText(file)))],
            _ => [new PageText(null, ReadText(file))]
        };
    }

    private static string ReadText(FileInfo file)
    {
        var bytes = File.ReadAllBytes(file.FullName);
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            try { return Encoding.GetEncoding(1251).GetString(bytes); }
            catch (Exception) { throw new RagException("validation_error", "Файл не в UTF-8 и не в CP1251", 422); }
        }
    }

    private static string ExtractDocx(FileInfo file)
    {
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        try
        {
            using var archive = ZipFile.OpenRead(file.FullName);
            var entry = archive.GetEntry("word/document.xml") ?? throw new RagException("validation_error", "Повреждённый DOCX", 422);
            using var stream = entry.Open();
            var doc = XDocument.Load(stream);
            var lines = new List<string>();
            foreach (var paragraph in doc.Descendants(w + "p"))
            {
                var text = string.Concat(paragraph.Descendants(w + "t").Select(t => t.Value)).Trim();
                if (text.Length == 0) continue;
                var style = paragraph.Element(w + "pPr")?.Element(w + "pStyle")?.Attribute(w + "val")?.Value ?? "";
                var level = 0;
                if (style.Contains("Heading", StringComparison.OrdinalIgnoreCase) || style.Contains("Заголовок", StringComparison.OrdinalIgnoreCase))
                {
                    var digit = Regex.Match(style, @"\d");
                    level = digit.Success ? Math.Clamp(int.Parse(digit.Value), 1, 6) : 1;
                }
                lines.Add((level > 0 ? new string('#', level) + " " : "") + text);
            }
            return string.Join("\n\n", lines);
        }
        catch (InvalidDataException) { throw new RagException("validation_error", "Повреждённый DOCX", 422); }
        catch (System.Xml.XmlException) { throw new RagException("validation_error", "Повреждённый DOCX", 422); }
    }

    [GeneratedRegex(@"<(script|style|noscript)[^>]*>.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex SkipHtml();
    [GeneratedRegex(@"<h([1-6])[^>]*>(.*?)</h\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex HeadingHtml();
    [GeneratedRegex(@"<(?:br|/p|/div|/li|/tr|/section|/article)[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockHtml();
    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagHtml();

    private static string ExtractHtml(string raw)
    {
        var text = SkipHtml().Replace(raw, " ");
        text = HeadingHtml().Replace(text, m => "\n\n" + new string('#', int.Parse(m.Groups[1].Value)) + " " + m.Groups[2].Value.Trim() + "\n\n");
        text = BlockHtml().Replace(text, "\n");
        text = TagHtml().Replace(text, " ");
        return WebUtility.HtmlDecode(text);
    }

    [GeneratedRegex(@"stream\r?\n(.*?)\r?\nendstream", RegexOptions.Singleline)]
    private static partial Regex PdfStream();
    [GeneratedRegex(@"\((?:\\.|[^\\()])*\)")]
    private static partial Regex PdfStrings();
    [GeneratedRegex(@"\b(?:Tj|TJ|'|"")\b")]
    private static partial Regex PdfTextOp();

    private static List<PageText> ExtractPdf(FileInfo file)
    {
        // Минимальное извлечение текста из простых PDF без новых зависимостей: распаковываем
        // FlateDecode-потоки и читаем строковые литералы операторов Tj/TJ. Сложная вёрстка,
        // сканы и OCR требуют внешнего извлечения; ограничение описано в документации.
        var raw = Encoding.Latin1.GetString(File.ReadAllBytes(file.FullName));
        var builder = new StringBuilder();
        foreach (Match match in PdfStream().Matches(raw))
        {
            var data = Encoding.Latin1.GetBytes(match.Groups[1].Value);
            string content;
            try
            {
                using var input = new MemoryStream(data);
                using var zlib = new ZLibStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream();
                zlib.CopyTo(output);
                content = Encoding.Latin1.GetString(output.ToArray());
            }
            catch (Exception) { content = match.Groups[1].Value; }
            if (!PdfTextOp().IsMatch(content)) continue;
            foreach (Match textMatch in PdfStrings().Matches(content))
                builder.Append(UnescapePdf(textMatch.Value[1..^1])).Append(' ');
            builder.Append('\n');
        }
        var result = Clean(builder.ToString());
        if (result.Length == 0) throw new RagException("validation_error", "Не удалось извлечь текст PDF (возможен скан или сложная вёрстка)", 422);
        return [new PageText(1, result)];
    }

    private static string UnescapePdf(string value)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '\\' && i + 1 < value.Length)
            {
                i++;
                builder.Append(value[i] switch
                {
                    'n' => '\n', 'r' => '\r', 't' => '\t', 'b' => '\b', 'f' => '\f',
                    '(' => '(', ')' => ')', '\\' => '\\', _ => value[i]
                });
            }
            else builder.Append(value[i]);
        }
        return builder.ToString();
    }

    /// <summary>Нормализует пробелы и убирает колонтитулы с номерами страниц.</summary>
    public static string Clean(string text)
    {
        var normalized = text.Replace("\u00a0", " ").Replace("\r\n", "\n").Replace("\r", "\n");
        var lines = new List<string>();
        foreach (var line in normalized.Split('\n'))
        {
            var trimmed = line.TrimEnd();
            if (Regex.IsMatch(trimmed, @"^\s*(?:стр\.?\s*)?\d{1,4}\s*$") && !trimmed.TrimStart().StartsWith('#')) continue;
            lines.Add(Regex.Replace(trimmed, @"[ \t]+", " "));
        }
        return Regex.Replace(string.Join("\n", lines), @"\n{3,}", "\n\n").Trim();
    }
}

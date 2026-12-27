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

    private static List<PageText> ExtractPdf(FileInfo file)
    {
        using var stream = file.OpenRead();
        try
        {
            var pages = PdfText.Read(stream).Select(p => new PageText(p.Number, Clean(p.Text)))
                .Where(p => p.Text.Length > 0).ToList();
            if (pages.Count == 0) throw new InvalidDataException();
            return pages;
        }
        catch (InvalidDataException)
        {
            throw new RagException("validation_error", "PDF повреждён, защищён или не содержит текстового слоя", 422);
        }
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

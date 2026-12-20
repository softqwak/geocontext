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

/// <summary>Страница извлечённого текста.</summary>
/// <param name="Page">Номер страницы или null.</param>
/// <param name="Text">Текст.</param>
public sealed record PageText(int? Page, string Text);

/// <summary>Чанк документа.</summary>
/// <param name="Index">Порядковый номер.</param>
/// <param name="Text">Текст.</param>
/// <param name="Section">Путь раздела.</param>
/// <param name="Page">Страница.</param>
/// <param name="TokenCount">Оценка токенов.</param>
/// <param name="ContentHash">Хеш текста.</param>
public sealed record Chunk(int Index, string Text, string Section, int? Page, int TokenCount, string ContentHash);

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

/// <summary>Структурный чанкер 300–600 токенов с перекрытием 10–15%.</summary>
public static partial class Chunker
{
    [GeneratedRegex(@"^(#{1,6})\s+(.+?)\s*#*\s*$")]
    private static partial Regex Heading();

    private sealed record Block(string Text, string Section, int? Page);

    private static List<string> SplitLong(string text, int maxTokens)
    {
        if (TextUtil.EstimateTokens(text) <= maxTokens) return [text];
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var limit = Math.Max(20, (int)(maxTokens / 1.3));
        var parts = new List<string>();
        for (var i = 0; i < words.Length; i += limit) parts.Add(string.Join(' ', words.Skip(i).Take(limit)));
        return parts;
    }

    private static List<Block> BuildBlocks(IReadOnlyList<(int? Page, string Text)> pages, int maxTokens)
    {
        var blocks = new List<Block>();
        var headings = new List<(int Level, string Title)>();
        foreach (var (page, pageText) in pages)
        {
            var currentSection = string.Join(" > ", headings.Select(h => h.Title));
            foreach (var rawParagraph in Regex.Split(pageText, @"\n\s*\n"))
            {
                var paragraph = rawParagraph.Trim();
                if (paragraph.Length == 0) continue;
                var buffer = new List<string>();
                void Flush()
                {
                    if (buffer.Count == 0) return;
                    var joined = string.Join(' ', buffer).Trim();
                    buffer.Clear();
                    if (joined.Length == 0) return;
                    foreach (var part in SplitLong(joined, maxTokens)) blocks.Add(new Block(part, currentSection, page));
                }
                foreach (var rawLine in paragraph.Split('\n'))
                {
                    var line = rawLine.Trim();
                    var match = Heading().Match(line);
                    if (match.Success)
                    {
                        Flush();
                        var level = match.Groups[1].Value.Length;
                        var title = match.Groups[2].Value.Trim();
                        headings.RemoveAll(h => h.Level >= level);
                        headings.Add((level, title));
                        currentSection = string.Join(" > ", headings.Select(h => h.Title));
                    }
                    else buffer.Add(line);
                }
                Flush();
            }
        }
        return blocks;
    }

    /// <summary>Режет страницы на чанки по заголовкам и абзацам.</summary>
    public static List<Chunk> ChunkPages(IReadOnlyList<(int? Page, string Text)> pages, ChunkingOptions options)
    {
        var blocks = BuildBlocks(pages, options.MaxTokens);
        var chunks = new List<Chunk>();
        if (blocks.Count == 0) return chunks;
        var overlap = Math.Max(0, (int)(options.TargetTokens * options.OverlapPercent / 100.0));
        void Add(string text, string section, int? page)
        {
            text = text.Trim();
            if (text.Length == 0) return;
            chunks.Add(new Chunk(chunks.Count, text, section, page, TextUtil.EstimateTokens(text),
                "sha256:" + TextUtil.Sha256(Encoding.UTF8.GetBytes(text))));
        }

        var current = new List<Block>();
        var currentSection = blocks[0].Section;
        void Flush()
        {
            if (current.Count == 0) return;
            var text = string.Join(' ', current.Select(b => b.Text));
            Add(text, current[0].Section, current[0].Page);
            var tailWords = (int)(overlap / 1.3);
            current = tailWords > 0
                ? [new Block(string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries).TakeLast(tailWords)),
                    current[^1].Section, current[^1].Page)]
                : [];
        }

        foreach (var block in blocks)
        {
            var currentTokens = current.Count > 0 ? TextUtil.EstimateTokens(string.Join(' ', current.Select(b => b.Text))) : 0;
            if (current.Count > 1 && current[0].Section != block.Section && currentTokens < options.MinTokens)
            {
                current.Add(block);
                continue;
            }
            if (block.Section != currentSection && current.Count > 1)
            {
                Flush();
                current = [];
                currentSection = block.Section;
            }
            currentTokens = current.Count > 0 ? TextUtil.EstimateTokens(string.Join(' ', current.Select(b => b.Text))) : 0;
            var blockTokens = TextUtil.EstimateTokens(block.Text);
            if (current.Count > 0 && currentTokens + blockTokens > options.TargetTokens && currentTokens >= options.MinTokens)
                Flush();
            current.Add(block);
            currentSection = block.Section;
            if (TextUtil.EstimateTokens(string.Join(' ', current.Select(b => b.Text))) >= options.TargetTokens) Flush();
        }
        if (current.Count > 0)
        {
            var tailTokens = TextUtil.EstimateTokens(string.Join(' ', current.Select(b => b.Text)));
            if (chunks.Count > 0 && tailTokens < options.MinTokens && chunks[^1].Section == current[0].Section)
            {
                var previous = chunks[^1];
                chunks.RemoveAt(chunks.Count - 1);
                Add(previous.Text + " " + string.Join(' ', current.Select(b => b.Text)), previous.Section, previous.Page);
            }
            else Add(string.Join(' ', current.Select(b => b.Text)), current[0].Section, current[0].Page);
        }
        return chunks;
    }
}

using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace GeoContext.Rag;

/// <summary>Чанк документа.</summary>
/// <param name="Index">Порядковый номер.</param>
/// <param name="Text">Текст.</param>
/// <param name="Section">Путь раздела.</param>
/// <param name="Page">Страница.</param>
/// <param name="TokenCount">Оценка токенов.</param>
/// <param name="ContentHash">Хеш текста.</param>
public sealed record Chunk(int Index, string Text, string Section, int? Page, int TokenCount, string ContentHash);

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

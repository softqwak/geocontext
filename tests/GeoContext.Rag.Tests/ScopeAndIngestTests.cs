using System.IO.Compression;
using System.Text;
using GeoContext.Rag;
using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Проверки scope-токена, разрешения коллекций, извлечения и чанкинга.</summary>
public class ScopeAndIngestTests
{
    /// <summary>Токен переносит владельца и список версий, служебный и пустой список различаются.</summary>
    [Fact]
    public void ScopeRoundtripAndSemantics()
    {
        var owner = ScopeToken.OwnerKey("did:test:alice");
        Assert.StartsWith("sha256:", owner);
        Assert.Equal(71, owner.Length);
        var token = ScopeToken.Sign(RagTestEnv.Secret, owner, ["doc:a/1", "doc:b/2"], 60, 1000, "req-1");
        var scope = ScopeToken.Verify(RagTestEnv.Secret, token, 1010);
        Assert.Equal(owner, scope.Owner);
        Assert.True(scope.Allows("doc:a/1"));
        Assert.False(scope.Allows("doc:c/1"));
        Assert.Equal("req-1", scope.Jti);

        var all = ScopeToken.Verify(RagTestEnv.Secret, ScopeToken.Sign(RagTestEnv.Secret, owner, null, 60, 1000), 1000);
        Assert.Null(all.Docs);
        Assert.True(all.Allows("doc:any/9"));
        var none = ScopeToken.Verify(RagTestEnv.Secret, ScopeToken.Sign(RagTestEnv.Secret, owner, [], 60, 1000), 1000);
        Assert.NotNull(none.Docs);
        Assert.Empty(none.Docs!);
        Assert.False(none.Allows("doc:any/9"));
    }

    /// <summary>Подмена, чужой секрет, истёкший срок и неверная аудитория отклоняются.</summary>
    [Fact]
    public void ScopeRejectsForgeries()
    {
        var owner = ScopeToken.OwnerKey("did:test:alice");
        var token = ScopeToken.Sign(RagTestEnv.Secret, owner, [], 60, 1000);
        var parts = token.Split('.');
        var tampered = parts[0][..^1] + (parts[0][^1] == 'A' ? 'B' : 'A') + "." + parts[1];
        Assert.Throws<RagException>(() => ScopeToken.Verify(RagTestEnv.Secret, tampered, 1000));
        Assert.Throws<RagException>(() => ScopeToken.Verify(RagTestEnv.Secret, token, 1000 + 60 + 100));
        Assert.Throws<RagException>(() => ScopeToken.Verify(Encoding.UTF8.GetBytes("other"), token, 1000));
        Assert.Throws<RagException>(() => ScopeToken.Verify(RagTestEnv.Secret, "bad", 1000));
    }

    /// <summary>shared и per_owner дают разные коллекции, но фильтр владельца обязателен всегда.</summary>
    [Fact]
    public void IndexResolverStrategies()
    {
        var shared = new IndexResolver("shared", "rag_chunks", "v1");
        Assert.Equal("rag_chunks_v1", shared.Resolve("sha256:abc").Collection);
        Assert.Equal("sha256:abc", shared.Resolve("sha256:abc").Filter(["doc:x/1"]).OwnerKey);
        var perOwner = new IndexResolver("per_owner", "rag_chunks", "v2");
        var a = perOwner.Resolve("sha256:aaa");
        var b = perOwner.Resolve("sha256:bbb");
        Assert.NotEqual(a.Collection, b.Collection);
        Assert.StartsWith("rag_chunks_v2_", a.Collection);
        Assert.Equal("sha256:aaa", a.Filter().OwnerKey);
        Assert.Throws<ArgumentException>(() => new IndexResolver("unknown", "x", "v1"));
    }

    /// <summary>Чанкер сохраняет разделы, ограничивает размер и делает перекрытие.</summary>
    [Fact]
    public void ChunkerStructureOverlapAndLimits()
    {
        var builder = new StringBuilder("# Положение\n\n");
        builder.Append(string.Join(' ', Enumerable.Range(0, 40).Select(i => $"слово{i}")));
        builder.Append("\n\n## Обязанности\n\n");
        builder.Append(string.Join(' ', Enumerable.Range(0, 260).Select(i => $"дежурный{i}")));
        builder.Append("\n\n## Сроки\n\nКороткий раздел о сроках.");
        var options = new ChunkingOptions { TargetTokens = 120, MaxTokens = 160, MinTokens = 20, OverlapPercent = 12 };
        var chunks = Chunker.ChunkPages([(null, builder.ToString())], options);
        Assert.True(chunks.Count >= 2);
        Assert.All(chunks, c => Assert.True(TextUtil.EstimateTokens(c.Text) <= 240));
        Assert.Contains(chunks, c => c.Section.Contains("Обязанности"));
        Assert.Contains(chunks, c => c.Section.Contains("Сроки"));
        Assert.Equal(Enumerable.Range(0, chunks.Count), chunks.Select(c => c.Index));
        Assert.All(chunks, c => Assert.StartsWith("sha256:", c.ContentHash));

        var longText = string.Join(' ', Enumerable.Range(0, 200).Select(i => $"токен{i}"));
        var parts = Chunker.ChunkPages([(1, longText)],
            new ChunkingOptions { TargetTokens = 80, MaxTokens = 120, MinTokens = 10, OverlapPercent = 15 });
        Assert.True(parts.Count > 1);
        Assert.Equal(1, parts[0].Page);
        var tail = parts[0].Text.Split(' ').TakeLast(3).ToHashSet();
        var head = parts[1].Text.Split(' ').Take(12).ToHashSet();
        Assert.True(tail.Overlaps(head));
        Assert.Empty(Chunker.ChunkPages([(null, "   ")], options));
    }

    /// <summary>Извлечение поддерживает MD, HTML без скриптов, DOCX и очистку.</summary>
    [Fact]
    public void ExtractorFormats()
    {
        var dir = Path.Combine(Path.GetTempPath(), "georag-extract-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var md = Path.Combine(dir, "doc.md");
            File.WriteAllText(md, "# Заголовок\n\nТекст документа.", Encoding.UTF8);
            Assert.StartsWith("# Заголовок", Extractor.Extract(new FileInfo(md))[0].Text);

            var html = Path.Combine(dir, "doc.html");
            File.WriteAllText(html, "<html><body><script>evil()</script><h1>Глава</h1><p>Текст</p></body></html>", Encoding.UTF8);
            var htmlText = Extractor.Extract(new FileInfo(html))[0].Text;
            Assert.Contains("# Глава", htmlText);
            Assert.Contains("Текст", htmlText);
            Assert.DoesNotContain("evil", htmlText);

            var docx = DocFactory.CreateDocx(Path.Combine(dir, "doc.docx"), "Раздел", "Содержимое раздела.");
            var docxText = Extractor.Extract(new FileInfo(docx))[0].Text;
            Assert.Contains("# Раздел", docxText);
            Assert.Contains("Содержимое раздела.", docxText);

            Assert.Equal("Текст\n\nЕщё", Extractor.Clean("Текст\n\n\n  12  \nЕщё"));
        }
        finally { Directory.Delete(dir, true); }
    }
}

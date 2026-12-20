using System.IO.Compression;
using System.Text;
using GeoContext.Rag;

namespace GeoContext.Rag.Tests;

/// <summary>Временное окружение сервиса RAG с фейковыми провайдерами.</summary>
public sealed class RagTestEnv : IDisposable
{
    /// <summary>Тестовый секрет HMAC.</summary>
    public const string SecretText = "test-secret-key-for-rag";
    /// <summary>Секрет в байтах.</summary>
    public static readonly byte[] Secret = Encoding.UTF8.GetBytes(SecretText);

    /// <summary>Корень временных файлов.</summary>
    public string Root { get; }
    /// <summary>Корень оригиналов.</summary>
    public string Originals { get; }
    /// <summary>Конфигурация.</summary>
    public RagConfig Config { get; }
    /// <summary>Проверяемый сервис.</summary>
    public RagService Service { get; }

    /// <summary>Создаёт временные каталоги и сервис без фонового работника.</summary>
    public RagTestEnv(string strategy = "shared")
    {
        Root = Path.Combine(Path.GetTempPath(), "georag-" + Guid.NewGuid().ToString("N"));
        Originals = Path.Combine(Root, "originals");
        Directory.CreateDirectory(Originals);
        Config = new RagConfig
        {
            Service = new ServiceOptions
            {
                DataDir = Path.Combine(Root, "data"), OriginalsRoot = Originals, TokenSecret = SecretText,
                LogDir = Path.Combine(Root, "data", "logs"), IndexVersion = "v1", QueryWaitSeconds = 1
            },
            Providers = new ProviderOptions { Mode = "fake" },
            Storage = new StorageOptions { Strategy = strategy }
        };
        Service = new RagService(Config, startWorker: false);
    }

    /// <summary>Создаёт документ в томе оригиналов, подписывает scope и ставит индексацию в очередь.</summary>
    public (DocMeta Doc, string JobId, string Token, Scope Scope, string Sha) AddDocument(string ownerDid, string name,
        string text, int version = 1, string? docId = null, string[]? docs = null, string mime = "text/markdown")
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        File.WriteAllBytes(Path.Combine(Originals, sha), bytes);
        docId ??= "doc:" + sha[..8];
        var address = $"{docId}/{version}";
        var doc = new DocMeta
        {
            Address = address, DocId = docId, Version = version, Source = name, Title = name, Mime = mime, Lang = "ru", Sha256 = sha
        };
        var token = ScopeToken.Sign(Secret, ownerDid, docs ?? [address]);
        var scope = Service.CheckScope(token);
        var result = Service.EnqueueIngest(scope, doc, sha);
        return (doc, result.JobId, token, scope, sha);
    }

    /// <summary>Scope для владельца.</summary>
    public Scope ScopeFor(string ownerDid, string[]? docs = null) =>
        Service.CheckScope(ScopeToken.Sign(Secret, ownerDid, docs));

    /// <summary>Удаляет временные файлы.</summary>
    public void Dispose()
    {
        Service.Dispose();
        try { if (Directory.Exists(Root)) Directory.Delete(Root, true); } catch (IOException) { }
    }
}

/// <summary>Вспомогательные форматы документов для тестов.</summary>
public static class DocFactory
{
    /// <summary>Создаёт минимальный DOCX с заголовком и абзацем.</summary>
    public static string CreateDocx(string path, string heading, string body)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        var entry = archive.CreateEntry("word/document.xml");
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write($"""
            <?xml version="1.0" encoding="UTF-8"?>
            <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>
            <w:p><w:pPr><w:pStyle w:val="Heading1"/></w:pPr><w:r><w:t>{heading}</w:t></w:r></w:p>
            <w:p><w:r><w:t>{body}</w:t></w:r></w:p></w:body></w:document>
            """);
        return path;
    }
}

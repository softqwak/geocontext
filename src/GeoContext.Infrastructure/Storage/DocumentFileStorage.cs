namespace GeoContext;

/// <summary>Оригиналы документов в томе данных приложения, адресуемые по SHA-256.</summary>
public sealed class DocumentFileStorage : IDocumentStorage
{
    private readonly string root;

    /// <summary>Создаёт хранилище в каталоге data/documents.</summary>
    public DocumentFileStorage(string dataRoot)
    {
        root = Path.Combine(dataRoot, "documents");
        Directory.CreateDirectory(root);
    }

    private string PathFor(string relativePath)
    {
        var name = Path.GetFileName(relativePath);
        if (name != relativePath || name.Length != 64 || !name.All(Uri.IsHexDigit))
            throw new ArgumentException("Некорректный путь оригинала", nameof(relativePath));
        return Path.Combine(root, name);
    }

    /// <inheritdoc/>
    public string Save(byte[] content, string sha256)
    {
        var target = PathFor(sha256);
        if (File.Exists(target)) return sha256;
        var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(temp, content);
        try
        {
            File.Move(temp, target);
        }
        catch (IOException) when (File.Exists(target))
        {
            File.Delete(temp);
        }
        return sha256;
    }

    /// <inheritdoc/>
    public bool Exists(string relativePath) => File.Exists(PathFor(relativePath));

    /// <inheritdoc/>
    public byte[]? Read(string relativePath)
    {
        var path = PathFor(relativePath);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }
}

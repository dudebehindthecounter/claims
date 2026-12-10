namespace Claims.Api.Infrastructure.Documents;

/// <summary>File-system store for uploaded documents. Files are named by a generated key, never by the uploaded name.</summary>
public sealed class DocumentStorage
{
    private readonly string _root;

    public DocumentStorage(IConfiguration configuration, IHostEnvironment environment)
    {
        var configured = configuration["Documents:StoragePath"] ?? "App_Data/documents";
        _root = Path.GetFullPath(configured, environment.ContentRootPath);
        Directory.CreateDirectory(_root);
    }

    public async Task<string> SaveAsync(Stream content, CancellationToken ct)
    {
        var key = $"{Guid.NewGuid():N}.bin";
        await using var file = new FileStream(PathFor(key), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await content.CopyToAsync(file, ct);
        return key;
    }

    public Stream OpenRead(string storageKey) =>
        new FileStream(PathFor(storageKey), FileMode.Open, FileAccess.Read, FileShare.Read);

    public void Delete(string storageKey)
    {
        try { File.Delete(PathFor(storageKey)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private string PathFor(string storageKey)
    {
        var path = Path.GetFullPath(Path.Combine(_root, storageKey));
        if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException("Invalid storage key.", nameof(storageKey));
        return path;
    }
}

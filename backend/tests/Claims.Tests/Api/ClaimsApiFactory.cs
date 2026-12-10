using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace Claims.Tests.Api;

public sealed class ClaimsApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"claims-test-{Guid.NewGuid()}.db");
    private readonly string _documentsPath = Path.Combine(Path.GetTempPath(), $"claims-docs-{Guid.NewGuid()}");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Messaging:Transport", "InMemory");
        builder.UseSetting("Seed:SampleClaims", "false");
        builder.UseSetting("ConnectionStrings:Claims", $"Data Source={_dbPath}");
        builder.UseSetting("Documents:StoragePath", _documentsPath);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        SqliteConnection.ClearAllPools();
        foreach (var path in new[] { _dbPath, _dbPath + "-wal", _dbPath + "-shm" })
            TryDelete(() => File.Delete(path));
        TryDelete(() => { if (Directory.Exists(_documentsPath)) Directory.Delete(_documentsPath, true); });
    }

    private static void TryDelete(Action delete)
    {
        try { delete(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

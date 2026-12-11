using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Claims.Api.Auth;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Claims.Tests.Api;

public class ClaimsApiFactory : WebApplicationFactory<Program>
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public const string TestSigningKey = "test-only-signing-key-not-a-secret-0123456789";

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"claims-test-{Guid.NewGuid()}.db");
    private readonly string _documentsPath = Path.Combine(Path.GetTempPath(), $"claims-docs-{Guid.NewGuid()}");

    /// <summary>Settable clock registered as the DI TimeProvider. Create authenticated clients after advancing it.</summary>
    // Ticks 1 ms per read so claims submitted back-to-back keep a stable newest-first order, as with the real clock.
    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow) { AutoAdvanceAmount = TimeSpan.FromMilliseconds(1) };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Messaging:Transport", "InMemory");
        // Poll faster than the 500 ms default so tests waiting on the pipeline stay quick.
        builder.UseSetting("Messaging:OutboxPollMs", "50");
        builder.UseSetting("Seed:SampleClaims", "false");
        builder.UseSetting("ConnectionStrings:Claims", $"Data Source={_dbPath}");
        builder.UseSetting("Documents:StoragePath", _documentsPath);
        // appsettings.json carries no signing key (it comes from user-secrets or Jwt__SigningKey), so tests supply their own.
        builder.UseSetting("Jwt:SigningKey", TestSigningKey);
        builder.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock)));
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

public static class ClaimsApiFactoryExtensions
{
    /// <summary>Logs in as the given demo user and returns a fresh client carrying the bearer token.</summary>
    public static async Task<HttpClient> ClientForAsync(this WebApplicationFactory<Program> factory, string email)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email));
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(ClaimsApiFactory.Json)
                    ?? throw new InvalidOperationException("Empty login response.");
        var authed = factory.CreateClient();
        authed.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        return authed;
    }

    /// <summary>
    /// Waits until automatic triage has saved the claim. Commands issued before that can race the triage save
    /// (both bump <c>Claim.Version</c>) and get a legitimate 409, so tests that mutate a claim call this first.
    /// </summary>
    public static Task WaitForTriageAsync(this WebApplicationFactory<Program> factory, Guid claimId) =>
        Eventually.AssertAsync(async () =>
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            return await db.Claims.AsNoTracking().AnyAsync(c => c.Id == claimId && c.Priority != ClaimPriority.Unassessed);
        });
}

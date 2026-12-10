using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Claims.Tests.Api;

public class TriageSweepTests
{
    /// <summary>A factory whose database already exists before the host starts, as after a restart.</summary>
    private sealed class ExistingDatabaseFactory(string dbPath) : ClaimsApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("ConnectionStrings:Claims", $"Data Source={dbPath}");
        }
    }

    [Fact]
    public async Task Startup_sweep_triages_unassessed_open_claims()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"claims-sweep-{Guid.NewGuid()}.db");
        try
        {
            // The ClaimSubmitted message was handed to the in-memory channel (row marked published) and then lost.
            Guid claimId;
            var options = new DbContextOptionsBuilder<ClaimsDbContext>().UseSqlite($"Data Source={dbPath}").Options;
            await using (var db = new ClaimsDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                var claim = Claim.Submit(new NewClaim(SeedData.AliceId, ClaimType.Motor, Market.UK, "POL-1",
                    DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-2)), "Lost triage", 1_500_000,
                    new MotorDetails("AB12 CDE", false), null), DateTimeOffset.UtcNow);
                claimId = claim.Id;
                db.Claims.Add(claim);
                await db.SaveChangesAsync();
                await db.Outbox.ExecuteUpdateAsync(s => s.SetProperty(o => o.PublishedAt, DateTimeOffset.UtcNow));
            }

            using var factory = new ExistingDatabaseFactory(dbPath);
            await using var scope = factory.Services.CreateAsyncScope(); // starts the host, which runs the sweep
            var appDb = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();

            var triaged = await appDb.Claims.AsNoTracking().SingleAsync(c => c.Id == claimId);
            Assert.Equal(ClaimPriority.High, triaged.Priority);
            Assert.Equal(1_500_000, triaged.ReserveAmountMinor);
            Assert.True(await appDb.Timeline.AnyAsync(t => t.ClaimId == claimId && t.EventType == nameof(ClaimTriaged)));
            Assert.True(await appDb.Outbox.AnyAsync(o => o.ClaimId == claimId && o.EventType == nameof(ClaimTriaged)));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var path in new[] { dbPath, dbPath + "-wal", dbPath + "-shm" })
                try { File.Delete(path); } catch (IOException) { }
        }
    }
}

using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Claims.Tests.Api;

/// <summary>Outbox polling is effectively off, so these tests observe raw persistence without the async pipeline racing them.</summary>
public sealed class PersistenceFactory : ClaimsApiFactory
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Messaging:OutboxPollMs", int.MaxValue.ToString());
    }
}

public class PersistenceTests : IClassFixture<PersistenceFactory>
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private readonly ClaimsApiFactory _factory;

    public PersistenceTests(PersistenceFactory factory) => _factory = factory;

    private static Claim NewMotorClaim() => Claim.Submit(new NewClaim(SeedData.AliceId, ClaimType.Motor, Market.UK,
        "POL-1", new DateOnly(2026, 11, 20), "Rear-ended", 120_000, new MotorDetails("AB12 CDE", false), null), Now);

    [Fact]
    public async Task Saving_submitted_claim_writes_one_outbox_row_and_timeline_entry()
    {
        var claim = NewMotorClaim();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            db.Claims.Add(claim);
            await db.SaveChangesAsync();
        }

        using var read = _factory.Services.CreateScope();
        var rdb = read.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        var outbox = await rdb.Outbox.SingleAsync(o => o.ClaimId == claim.Id);
        Assert.Equal("ClaimSubmitted", outbox.EventType);
        Assert.Null(outbox.PublishedAt);
        Assert.Equal(Now, outbox.OccurredAt);
        var entry = await rdb.Timeline.SingleAsync(t => t.ClaimId == claim.Id);
        Assert.Equal($"Claim {claim.Reference} submitted", entry.Summary);
        Assert.Empty(claim.DomainEvents);
    }

    [Fact]
    public async Task Information_request_added_after_load_is_persisted()
    {
        var claim = NewMotorClaim();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            db.Claims.Add(claim);
            await db.SaveChangesAsync();
        }
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            var loaded = await db.Claims.Include(c => c.InformationRequests).SingleAsync(c => c.Id == claim.Id);
            loaded.PickUp(SeedData.OliviaId, Now);
            loaded.RequestInformation(SeedData.OliviaId, "Photos?", Now);
            await db.SaveChangesAsync();
        }
        using var read = _factory.Services.CreateScope();
        var rdb = read.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        var again = await rdb.Claims.Include(c => c.InformationRequests).SingleAsync(c => c.Id == claim.Id);
        Assert.Equal("Photos?", Assert.Single(again.InformationRequests).Question);
        Assert.Equal(new MotorDetails("AB12 CDE", false), again.Motor);
        Assert.Null(again.Property);
    }

    [Fact]
    public async Task Concurrent_pickup_from_two_contexts_throws_DbUpdateConcurrencyException()
    {
        var claim = NewMotorClaim();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            db.Claims.Add(claim);
            await db.SaveChangesAsync();
        }

        using var scopeA = _factory.Services.CreateScope();
        using var scopeB = _factory.Services.CreateScope();
        var dbA = scopeA.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        var dbB = scopeB.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        var a = await dbA.Claims.SingleAsync(c => c.Id == claim.Id);
        var b = await dbB.Claims.SingleAsync(c => c.Id == claim.Id);

        a.PickUp(SeedData.OliviaId, Now);
        await dbA.SaveChangesAsync();

        b.PickUp(SeedData.OmarId, Now);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => dbB.SaveChangesAsync());
    }

    [Fact]
    public async Task Seed_creates_four_users_and_no_claims_when_sampleClaims_false()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        await SeedData.SeedAsync(db, sampleClaims: false, Now); // idempotent: second run after startup seed
        var emails = await db.Users.Select(u => u.Email).OrderBy(e => e).ToListAsync();
        Assert.Equal(["alice@claimant.demo", "bob@claimant.demo", "olivia@officer.demo", "omar@officer.demo"], emails);
        Assert.Equal(UserRole.ClaimsOfficer, (await db.Users.SingleAsync(u => u.Id == SeedData.OmarId)).Role);
    }

    [Fact]
    public async Task Sample_seed_adds_claims_across_markets_with_some_older_than_14_days()
    {
        var path = Path.Combine(Path.GetTempPath(), $"claims-seed-{Guid.NewGuid()}.db");
        var options = new DbContextOptionsBuilder<ClaimsDbContext>().UseSqlite($"Data Source={path}").Options;
        try
        {
            await using (var db = new ClaimsDbContext(options))
            {
                await db.Database.EnsureCreatedAsync();
                await SeedData.SeedAsync(db, sampleClaims: true, Now);
                await SeedData.SeedAsync(db, sampleClaims: true, Now);
                Assert.Equal(4, await db.Users.CountAsync());
                var claims = await db.Claims.ToListAsync();
                Assert.InRange(claims.Count, 10, 14);
                Assert.True(claims.Select(c => c.Market).Distinct().Count() >= 4);
                Assert.Contains(claims, c => c.IsOpen && c.SubmittedAt < Now.AddDays(-14));
                Assert.Contains(claims, c => c.Status == ClaimStatus.Settled);
                Assert.Equal(claims.Count, await db.Outbox.CountAsync(o => o.EventType == "ClaimSubmitted"));
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var f in new[] { path, path + "-wal", path + "-shm" }) if (File.Exists(f)) File.Delete(f);
        }
    }

    [Fact]
    public async Task Liability_sum_over_long_minor_translates_on_sqlite()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        var sum = await db.Claims.SumAsync(c => c.ReserveAmountMinor);
        Assert.True(sum >= 0);
    }

    [Fact]
    public async Task Duplicate_claim_reference_fails_to_save()
    {
        var first = NewMotorClaim();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            db.Claims.Add(first);
            await db.SaveChangesAsync();
        }

        using var scope2 = _factory.Services.CreateScope();
        var db2 = scope2.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        var second = NewMotorClaim();
        db2.Claims.Add(second);
        db2.Entry(second).Property(c => c.Reference).CurrentValue = first.Reference; // simulate a generator collision
        await Assert.ThrowsAsync<DbUpdateException>(() => db2.SaveChangesAsync());
    }
}

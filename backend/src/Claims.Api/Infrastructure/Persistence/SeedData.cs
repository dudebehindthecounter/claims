using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Infrastructure.Persistence;

public static class SeedData
{
    public static readonly Guid AliceId = Guid.Parse("a11ce000-0000-4000-8000-000000000001");
    public static readonly Guid BobId = Guid.Parse("b0b00000-0000-4000-8000-000000000002");
    public static readonly Guid OliviaId = Guid.Parse("01111a00-0000-4000-8000-000000000003");
    public static readonly Guid OmarId = Guid.Parse("0aa00000-0000-4000-8000-000000000004");

    public static async Task SeedAsync(ClaimsDbContext db, bool sampleClaims, DateTimeOffset now)
    {
        User[] users =
        [
            new() { Id = AliceId, Email = "alice@claimant.demo", DisplayName = "Alice Claimant", Role = UserRole.Claimant },
            new() { Id = BobId, Email = "bob@claimant.demo", DisplayName = "Bob Claimant", Role = UserRole.Claimant },
            new() { Id = OliviaId, Email = "olivia@officer.demo", DisplayName = "Olivia Officer", Role = UserRole.ClaimsOfficer },
            new() { Id = OmarId, Email = "omar@officer.demo", DisplayName = "Omar Officer", Role = UserRole.ClaimsOfficer },
        ];
        var existing = await db.Users.Select(u => u.Id).ToListAsync();
        db.Users.AddRange(users.Where(u => !existing.Contains(u.Id)));
        await db.SaveChangesAsync();

        if (!sampleClaims || await db.Claims.AnyAsync()) return;

        var seeded = new List<Claim>();
        Claim Submit(Guid claimant, ClaimType type, Market market, long amountMinor, int daysAgo, bool thirdParty = false)
        {
            var at = now.AddDays(-daysAgo);
            var incident = DateOnly.FromDateTime(at.UtcDateTime).AddDays(-2);
            var claim = type == ClaimType.Motor
                ? Claim.Submit(new NewClaim(claimant, type, market, $"POL-{market}-{seeded.Count + 1:000}", incident,
                    "Collision at junction", amountMinor, new MotorDetails($"AB{seeded.Count + 10} XYZ", thirdParty), null), at)
                : Claim.Submit(new NewClaim(claimant, type, market, $"POL-{market}-{seeded.Count + 1:000}", incident,
                    "Damage to insured property", amountMinor, null, new PropertyDetails("1 High Street", PropertyDamageType.Flood)), at);
            seeded.Add(claim);
            return claim;
        }
        void Triage(Claim c, int daysAgo)
        {
            var (priority, reserve) = TriagePolicy.Assess(c);
            c.ApplyTriage(priority, reserve, now.AddDays(-daysAgo).AddMinutes(1));
        }

        // Untouched submissions (one over SLA).
        Triage(Submit(AliceId, ClaimType.Motor, Market.UK, 250_000, 1), 1);
        Triage(Submit(BobId, ClaimType.Property, Market.IE, 1_500_000, 2), 2);
        Triage(Submit(AliceId, ClaimType.Motor, Market.FR, 80_000, 20, thirdParty: true), 20);

        // Under review, including over-SLA ones.
        var c4 = Submit(BobId, ClaimType.Property, Market.DE, 420_000, 5);
        Triage(c4, 5); c4.PickUp(OliviaId, now.AddDays(-4));
        var c5 = Submit(AliceId, ClaimType.Motor, Market.ES, 310_000, 18);
        Triage(c5, 18); c5.PickUp(OmarId, now.AddDays(-17));
        var c6 = Submit(BobId, ClaimType.Property, Market.NL, 2_200_000, 30);
        Triage(c6, 30); c6.PickUp(OliviaId, now.AddDays(-29));
        c6.AdjustReserve(OliviaId, 1_800_000, now.AddDays(-25));
        var c7 = Submit(AliceId, ClaimType.Motor, Market.UK, 95_000, 8);
        Triage(c7, 8); c7.PickUp(OmarId, now.AddDays(-7));

        // Information requested.
        var c8 = Submit(AliceId, ClaimType.Property, Market.UK, 560_000, 10);
        Triage(c8, 10); c8.PickUp(OliviaId, now.AddDays(-9));
        c8.RequestInformation(OliviaId, "Please upload photos of the damage.", now.AddDays(-8));
        var c9 = Submit(BobId, ClaimType.Motor, Market.IE, 140_000, 16, thirdParty: true);
        Triage(c9, 16); c9.PickUp(OmarId, now.AddDays(-15));
        c9.RequestInformation(OmarId, "Please provide the other driver's details.", now.AddDays(-14));

        // Closed.
        var c10 = Submit(AliceId, ClaimType.Motor, Market.FR, 180_000, 40);
        Triage(c10, 40); c10.PickUp(OliviaId, now.AddDays(-39));
        c10.Settle(OliviaId, 165_000, "Settled after assessment.", now.AddDays(-30));
        var c11 = Submit(BobId, ClaimType.Property, Market.DE, 75_000, 35);
        Triage(c11, 35); c11.PickUp(OmarId, now.AddDays(-34));
        c11.Reject(OmarId, "Damage predates the policy.", now.AddDays(-28));
        var c12 = Submit(AliceId, ClaimType.Property, Market.ES, 640_000, 12);
        Triage(c12, 12); c12.PickUp(OmarId, now.AddDays(-11));
        c12.Settle(OmarId, 600_000, null, now.AddDays(-6));

        db.Claims.AddRange(seeded);
        await db.SaveChangesAsync();

        // Seeded history is not live traffic: mark its outbox rows as already published.
        var ids = seeded.Select(c => c.Id).ToList();
        foreach (var row in await db.Outbox.Where(o => ids.Contains(o.ClaimId)).ToListAsync())
            row.PublishedAt = now;
        await db.SaveChangesAsync();
    }
}

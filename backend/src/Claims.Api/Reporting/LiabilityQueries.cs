using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Reporting;

public record LiabilityBreakdownDto(string Key, int OpenClaims, decimal OutstandingReserve);

public record LiabilitySummaryDto(string ReportingCurrency, int OpenClaims, decimal OutstandingReserve, decimal OutstandingClaimed,
    IReadOnlyList<LiabilityBreakdownDto> ByMarket, IReadOnlyList<LiabilityBreakdownDto> ByType, IReadOnlyList<LiabilityBreakdownDto> ByStatus,
    int SettledLast30Days, decimal SettledAmountLast30Days);

public static class LiabilityQueries
{
    private static readonly ClaimStatus[] OpenStatuses = [ClaimStatus.Submitted, ClaimStatus.UnderReview, ClaimStatus.InformationRequested];

    public static async Task<LiabilitySummaryDto> SummaryAsync(ClaimsDbContext db, DateTimeOffset now)
    {
        var windowStart = now.AddDays(-WorkloadQueries.WindowDays);
        var open = db.Claims.AsNoTracking().Where(c => c.Status != ClaimStatus.Settled && c.Status != ClaimStatus.Rejected);

        var totals = await open.GroupBy(c => 1)
            .Select(g => new { Count = g.Count(), Reserve = g.Sum(c => c.ReserveAmountMinor), Claimed = g.Sum(c => c.ClaimedAmountMinor) })
            .FirstOrDefaultAsync();

        var byMarket = await open.GroupBy(c => c.Market)
            .Select(g => new { g.Key, Count = g.Count(), Reserve = g.Sum(c => c.ReserveAmountMinor) }).ToListAsync();
        var byType = await open.GroupBy(c => c.Type)
            .Select(g => new { g.Key, Count = g.Count(), Reserve = g.Sum(c => c.ReserveAmountMinor) }).ToListAsync();
        var byStatus = await open.GroupBy(c => c.Status)
            .Select(g => new { g.Key, Count = g.Count(), Reserve = g.Sum(c => c.ReserveAmountMinor) }).ToListAsync();

        var settled = await db.Claims.AsNoTracking()
            .Where(c => c.Status == ClaimStatus.Settled && c.ClosedAt != null && c.ClosedAt >= windowStart)
            .GroupBy(c => 1)
            .Select(g => new { Count = g.Count(), Amount = g.Sum(c => c.SettledAmountMinor ?? 0) })
            .FirstOrDefaultAsync();

        return new LiabilitySummaryDto("GBP", totals?.Count ?? 0, Money.FromMinor(totals?.Reserve ?? 0), Money.FromMinor(totals?.Claimed ?? 0),
            Fill(Enum.GetValues<Market>(), byMarket.ToDictionary(x => x.Key, x => (x.Count, x.Reserve))),
            Fill(Enum.GetValues<ClaimType>(), byType.ToDictionary(x => x.Key, x => (x.Count, x.Reserve))),
            Fill(OpenStatuses, byStatus.ToDictionary(x => x.Key, x => (x.Count, x.Reserve))),
            settled?.Count ?? 0, Money.FromMinor(settled?.Amount ?? 0));
    }

    /// <summary>Lists every key (zero-filled) in enum order.</summary>
    private static List<LiabilityBreakdownDto> Fill<T>(IEnumerable<T> keys, Dictionary<T, (int Count, long Reserve)> found) where T : struct, Enum =>
        keys.Select(k => found.TryGetValue(k, out var v)
            ? new LiabilityBreakdownDto(k.ToString(), v.Count, Money.FromMinor(v.Reserve))
            : new LiabilityBreakdownDto(k.ToString(), 0, 0m)).ToList();
}

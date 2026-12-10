using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Reporting;

public record MyWorkloadDto(int OpenAssigned, int UnderReview, int InformationRequested, int OverSla, int? OldestOpenAgeDays,
    int ClosedLast30Days, double? AvgDaysToClose);

public record OfficerWorkloadDto(Guid OfficerId, string Name, int OpenAssigned, int OverSla, int ClosedLast30Days);

public record TeamWorkloadDto(int Unassigned, int? OldestUnassignedAgeDays, IReadOnlyList<OfficerWorkloadDto> Officers);

public static class WorkloadQueries
{
    public const int SlaDays = 14;
    public const int WindowDays = 30;

    private static int AgeDays(DateTimeOffset now, DateTimeOffset submittedAt) => Math.Max(0, (int)(now - submittedAt).TotalDays);

    public static async Task<MyWorkloadDto> MineAsync(ClaimsDbContext db, Guid officerId, DateTimeOffset now)
    {
        var slaCutoff = now.AddDays(-SlaDays);
        var windowStart = now.AddDays(-WindowDays);
        var mine = db.Claims.AsNoTracking().Where(c => c.AssignedOfficerId == officerId);

        var open = await mine.Where(c => c.Status != ClaimStatus.Settled && c.Status != ClaimStatus.Rejected)
            .GroupBy(c => 1)
            .Select(g => new
            {
                Total = g.Count(),
                UnderReview = g.Count(c => c.Status == ClaimStatus.UnderReview),
                InfoRequested = g.Count(c => c.Status == ClaimStatus.InformationRequested),
                OverSla = g.Count(c => c.SubmittedAt < slaCutoff),
            }).FirstOrDefaultAsync();

        DateTimeOffset? oldest = await mine.Where(c => c.Status != ClaimStatus.Settled && c.Status != ClaimStatus.Rejected)
            .OrderBy(c => c.SubmittedAt).Select(c => (DateTimeOffset?)c.SubmittedAt).FirstOrDefaultAsync();

        // Averaging a date difference does not translate to SQLite, so fetch the minimal (SubmittedAt, ClosedAt) pairs.
        var closed = await mine.Where(c => c.ClosedAt != null && c.ClosedAt >= windowStart)
            .Select(c => new { c.SubmittedAt, c.ClosedAt }).ToListAsync();
        double? avg = closed.Count == 0 ? null : closed.Average(c => (c.ClosedAt!.Value - c.SubmittedAt).TotalDays);

        return new MyWorkloadDto(open?.Total ?? 0, open?.UnderReview ?? 0, open?.InfoRequested ?? 0, open?.OverSla ?? 0,
            oldest is null ? null : AgeDays(now, oldest.Value), closed.Count, avg);
    }

    public static async Task<TeamWorkloadDto> TeamAsync(ClaimsDbContext db, DateTimeOffset now)
    {
        var slaCutoff = now.AddDays(-SlaDays);
        var windowStart = now.AddDays(-WindowDays);
        var claims = db.Claims.AsNoTracking();

        var unassigned = await claims.Where(c => c.AssignedOfficerId == null && c.Status != ClaimStatus.Settled && c.Status != ClaimStatus.Rejected)
            .CountAsync();
        DateTimeOffset? oldest = await claims
            .Where(c => c.AssignedOfficerId == null && c.Status != ClaimStatus.Settled && c.Status != ClaimStatus.Rejected)
            .OrderBy(c => c.SubmittedAt).Select(c => (DateTimeOffset?)c.SubmittedAt).FirstOrDefaultAsync();

        var perOfficer = await claims.Where(c => c.AssignedOfficerId != null)
            .GroupBy(c => c.AssignedOfficerId!.Value)
            .Select(g => new
            {
                OfficerId = g.Key,
                Open = g.Count(c => c.Status != ClaimStatus.Settled && c.Status != ClaimStatus.Rejected),
                OverSla = g.Count(c => c.Status != ClaimStatus.Settled && c.Status != ClaimStatus.Rejected && c.SubmittedAt < slaCutoff),
                Closed = g.Count(c => c.ClosedAt != null && c.ClosedAt >= windowStart),
            }).ToDictionaryAsync(x => x.OfficerId);

        var officers = await db.Users.AsNoTracking().Where(u => u.Role == UserRole.ClaimsOfficer)
            .OrderBy(u => u.DisplayName).Select(u => new { u.Id, u.DisplayName }).ToListAsync();

        return new TeamWorkloadDto(unassigned, oldest is null ? null : AgeDays(now, oldest.Value),
            officers.Select(o => perOfficer.TryGetValue(o.Id, out var s)
                ? new OfficerWorkloadDto(o.Id, o.DisplayName, s.Open, s.OverSla, s.Closed)
                : new OfficerWorkloadDto(o.Id, o.DisplayName, 0, 0, 0)).ToList());
    }
}

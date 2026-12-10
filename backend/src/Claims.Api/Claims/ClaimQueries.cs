using Claims.Api.Auth;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Claims;

public static class ClaimQueries
{
    /// <summary>Loads a claim's detail. A claimant who does not own the claim gets the same NotFound as a missing claim.</summary>
    public static async Task<ClaimDetailDto> GetDetailAsync(ClaimsDbContext db, Guid claimId, CurrentUser user, DateTimeOffset now)
    {
        var claim = await db.Claims.AsNoTracking().Include(c => c.InformationRequests)
                        .FirstOrDefaultAsync(c => c.Id == claimId)
                    ?? throw new NotFoundException("Claim not found.");
        if (!user.IsOfficer && claim.ClaimantId != user.Id) throw new NotFoundException("Claim not found.");
        return await ToDetailAsync(db, claim, now);
    }

    public static async Task<ClaimDetailDto> ToDetailAsync(ClaimsDbContext db, Claim claim, DateTimeOffset now)
    {
        var documents = await db.Documents.AsNoTracking().Where(d => d.ClaimId == claim.Id)
            .OrderBy(d => d.UploadedAt)
            .Select(d => new DocumentDto(d.Id, d.FileName, d.ContentType, d.SizeBytes, d.UploadedAt))
            .ToListAsync();
        var timeline = await db.Timeline.AsNoTracking().Where(t => t.ClaimId == claim.Id)
            .OrderBy(t => t.OccurredAt)
            .Select(t => new TimelineEntryDto(t.EventType, t.Summary, t.OccurredAt))
            .ToListAsync();
        var requests = claim.InformationRequests.OrderBy(r => r.RequestedAt)
            .Select(r => new InformationRequestDto(r.Id, r.Question, r.RequestedAt, r.Response, r.RespondedAt)).ToList();
        var officerName = await OfficerNameAsync(db, claim.AssignedOfficerId);

        return new ClaimDetailDto(ToSummary(claim, officerName, now), claim.PolicyNumber, claim.IncidentDate,
            claim.Description, claim.Motor, claim.Property,
            claim.SettledAmountMinor is { } s ? Money.FromMinor(s) : null, claim.DecisionNotes,
            requests, documents, timeline);
    }

    public static async Task<List<ClaimSummaryDto>> ListForClaimantAsync(ClaimsDbContext db, Guid claimantId, DateTimeOffset now)
    {
        var claims = await db.Claims.AsNoTracking().Where(c => c.ClaimantId == claimantId).ToListAsync();
        var ids = claims.Select(c => c.AssignedOfficerId).OfType<Guid>().Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        return claims.OrderByDescending(c => c.SubmittedAt)
            .Select(c => ToSummary(c, c.AssignedOfficerId is { } o ? names.GetValueOrDefault(o) : null, now)).ToList();
    }

    public static ClaimSummaryDto ToSummary(Claim c, string? officerName, DateTimeOffset now) =>
        new(c.Id, c.Reference, c.Type, c.Market, c.Status, c.Priority, Money.FromMinor(c.ClaimedAmountMinor),
            Money.FromMinor(c.ReserveAmountMinor), c.AssignedOfficerId, officerName, c.SubmittedAt,
            (int)(now - c.SubmittedAt).TotalDays);

    private static async Task<string?> OfficerNameAsync(ClaimsDbContext db, Guid? officerId) =>
        officerId is null ? null
            : await db.Users.AsNoTracking().Where(u => u.Id == officerId).Select(u => u.DisplayName).FirstOrDefaultAsync();
}

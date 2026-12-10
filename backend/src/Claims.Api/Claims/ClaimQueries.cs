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
        return await ToDetailAsync(db, claim, now, internalView: user.IsOfficer);
    }

    /// <param name="internalView">True for officers. Claimants never see the reserve (the insurer's internal liability
    /// estimate): it is null in the summary, ReserveAdjusted entries are omitted and ClaimTriaged reads "Claim assessed".</param>
    public static async Task<ClaimDetailDto> ToDetailAsync(ClaimsDbContext db, Claim claim, DateTimeOffset now, bool internalView)
    {
        var documents = await db.Documents.AsNoTracking().Where(d => d.ClaimId == claim.Id)
            .OrderBy(d => d.UploadedAt)
            .Select(d => new DocumentDto(d.Id, d.FileName, d.ContentType, d.SizeBytes, d.UploadedAt))
            .ToListAsync();
        var timeline = await db.Timeline.AsNoTracking().Where(t => t.ClaimId == claim.Id)
            .OrderBy(t => t.OccurredAt)
            .Select(t => new TimelineEntryDto(t.EventType, t.Summary, t.OccurredAt))
            .ToListAsync();
        if (!internalView) timeline = timeline.Where(t => t.EventType != nameof(ReserveAdjusted))
            .Select(t => t.EventType == nameof(ClaimTriaged) ? t with { Summary = ClaimantTriageSummary } : t).ToList();
        var requests = claim.InformationRequests.OrderBy(r => r.RequestedAt)
            .Select(r => new InformationRequestDto(r.Id, r.Question, r.RequestedAt, r.Response, r.RespondedAt, r.CancelledAt)).ToList();
        var officerName = await OfficerNameAsync(db, claim.AssignedOfficerId);

        return new ClaimDetailDto(ToSummary(claim, officerName, now, includeReserve: internalView), claim.PolicyNumber, claim.IncidentDate,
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
            .Select(c => ToSummary(c, c.AssignedOfficerId is { } o ? names.GetValueOrDefault(o) : null, now, includeReserve: false)).ToList();
    }

    public static async Task<PagedResult<ClaimSummaryDto>> ListQueueAsync(ClaimsDbContext db, QueueFilter f, int page,
        int pageSize, Guid officerId, DateTimeOffset now)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = db.Claims.AsNoTracking().AsQueryable();
        if (f.Status is { } s) query = query.Where(c => c.Status == s);
        if (f.OpenOnly) query = query.Where(c => c.Status != ClaimStatus.Settled && c.Status != ClaimStatus.Rejected);
        if (f.Market is { } m) query = query.Where(c => c.Market == m);
        if (f.Type is { } t) query = query.Where(c => c.Type == t);
        if (f.Priority is { } p) query = query.Where(c => c.Priority == p);
        query = f.Assigned.ToLowerInvariant() switch
        {
            "me" => query.Where(c => c.AssignedOfficerId == officerId),
            "unassigned" => query.Where(c => c.AssignedOfficerId == null),
            "any" => query,
            _ => throw new ClaimValidationException("assigned must be me, unassigned or any."),
        };
        var total = await query.CountAsync();
        // Priority is stored as a string, so order by an explicit rank rather than alphabetically.
        var claims = await query.OrderBy(c => c.Priority == ClaimPriority.High ? 0 : 1).ThenBy(c => c.SubmittedAt)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        var ids = claims.Select(c => c.AssignedOfficerId).OfType<Guid>().Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.DisplayName);
        var items = claims.Select(c => ToSummary(c, c.AssignedOfficerId is { } o ? names.GetValueOrDefault(o) : null, now, includeReserve: true)).ToList();
        return new PagedResult<ClaimSummaryDto>(items, page, pageSize, total);
    }

    /// <summary>Age runs from submission to closure for a closed claim, so it stops growing once decided.</summary>
    public static ClaimSummaryDto ToSummary(Claim c, string? officerName, DateTimeOffset now, bool includeReserve) =>
        new(c.Id, c.Reference, c.Type, c.Market, c.Status, c.Priority, Money.FromMinor(c.ClaimedAmountMinor),
            includeReserve ? Money.FromMinor(c.ReserveAmountMinor) : null, c.AssignedOfficerId, officerName, c.SubmittedAt,
            (int)((c.ClosedAt ?? now) - c.SubmittedAt).TotalDays);

    private const string ClaimantTriageSummary = "Claim assessed";

    private static async Task<string?> OfficerNameAsync(ClaimsDbContext db, Guid? officerId) =>
        officerId is null ? null
            : await db.Users.AsNoTracking().Where(u => u.Id == officerId).Select(u => u.DisplayName).FirstOrDefaultAsync();
}

public record QueueFilter(ClaimStatus? Status, Market? Market, ClaimType? Type, ClaimPriority? Priority, string Assigned,
    bool OpenOnly = false);

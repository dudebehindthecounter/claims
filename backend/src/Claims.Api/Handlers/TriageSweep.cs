using Claims.Api.Claims;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Handlers;

/// <summary>
/// Startup recovery for triage. The in-memory transport marks an outbox row published once it is in the channel, so a
/// ClaimSubmitted message lost to a shutdown or a handler failure would leave the claim Unassessed with a zero reserve
/// (understating liability). On every start this re-triages open Unassessed claims through the normal save path, so
/// ClaimTriaged is still emitted (timeline + outbox). Idempotent: ApplyTriage is a no-op once a claim is triaged.
/// </summary>
public static class TriageSweep
{
    public static async Task<int> RunAsync(ClaimsDbContext db, TimeProvider time, ILogger logger, CancellationToken ct = default)
    {
        var ids = await db.Claims.AsNoTracking()
            .Where(c => c.Priority == ClaimPriority.Unassessed
                        && c.Status != ClaimStatus.Settled && c.Status != ClaimStatus.Rejected)
            .Select(c => c.Id).ToListAsync(ct);

        var triaged = 0;
        foreach (var id in ids)
        {
            try
            {
                await ClaimCommand.ExecuteAsync(db, id, claim =>
                {
                    var (priority, reserveMinor) = TriagePolicy.Assess(claim);
                    claim.ApplyTriage(priority, reserveMinor, time.GetUtcNow());
                }, ct: ct);
                triaged++;
            }
            catch (DbUpdateConcurrencyException e)
            {
                // Something else changed the claim twice in the meantime; the next start (or the live handler) retries.
                logger.LogWarning(e, "Startup triage sweep could not save claim {ClaimId}", id);
                db.ChangeTracker.Clear();
            }
        }
        if (ids.Count > 0) logger.LogInformation("Startup triage sweep triaged {Count} unassessed open claim(s)", triaged);
        return triaged;
    }
}

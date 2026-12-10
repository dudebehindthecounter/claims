using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Claims;

/// <summary>
/// Runs one state-changing command on a claim: load, apply, save. If the save loses an optimistic-concurrency race
/// (typically to async triage), the tracked changes are discarded, the claim is reloaded and the command is applied
/// once more. The domain re-validates on the fresh state, so a genuine conflict still ends in a 409.
/// </summary>
public static class ClaimCommand
{
    /// <param name="apply">Called with the loaded claim on each attempt. It may add other entities to <paramref name="db"/>.
    /// It should read the clock itself, so a retried attempt (which commits later) gets a fresh timestamp.</param>
    /// <param name="loaded">A claim the caller already loaded (tracked by <paramref name="db"/>) to use for the first attempt.</param>
    public static async Task<Claim> ExecuteAsync(ClaimsDbContext db, Guid claimId, Action<Claim> apply,
        Claim? loaded = null, CancellationToken ct = default)
    {
        var claim = loaded ?? await LoadAsync(db, claimId, ct);
        try
        {
            apply(claim);
            await db.SaveChangesAsync(ct);
            return claim;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear(); // drops the stale claim and the outbox/timeline rows captured for it
        }

        claim = await LoadAsync(db, claimId, ct);
        apply(claim);
        await db.SaveChangesAsync(ct); // a second conflict propagates (409)
        return claim;
    }

    private static async Task<Claim> LoadAsync(ClaimsDbContext db, Guid claimId, CancellationToken ct) =>
        await db.Claims.Include(c => c.InformationRequests).FirstOrDefaultAsync(c => c.Id == claimId, ct)
        ?? throw new NotFoundException("Claim not found.");
}

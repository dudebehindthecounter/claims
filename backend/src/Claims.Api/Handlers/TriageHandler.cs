using Claims.Api.Infrastructure.Messaging;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Handlers;

/// <summary>Triages a submitted claim. The resulting ClaimTriaged event reaches the outbox in the dispatcher's save.</summary>
public sealed class TriageHandler(TimeProvider time) : IEventHandler
{
    public string Name => "triage";

    public bool CanHandle(string eventType) => eventType == nameof(ClaimSubmitted);

    public async Task HandleAsync(EventEnvelope envelope, ClaimsDbContext db, CancellationToken ct)
    {
        var claim = await db.Claims.Include(c => c.InformationRequests).FirstOrDefaultAsync(c => c.Id == envelope.ClaimId, ct)
                    ?? throw new InvalidOperationException($"Claim {envelope.ClaimId} for event {envelope.EventId} not found.");
        var (priority, reserveMinor) = TriagePolicy.Assess(claim);
        claim.ApplyTriage(priority, reserveMinor, time.GetUtcNow()); // idempotent: a no-op if already triaged or closed
    }
}

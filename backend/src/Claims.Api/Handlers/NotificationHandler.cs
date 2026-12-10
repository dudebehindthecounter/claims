using System.Globalization;
using Claims.Api.Infrastructure.Messaging;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Handlers;

/// <summary>Turns claim events into in-app notifications for the claimant or the officer.</summary>
public sealed class NotificationHandler(TimeProvider time) : IEventHandler
{
    private static readonly CultureInfo Gb = CultureInfo.GetCultureInfo("en-GB");

    private static readonly HashSet<string> Handled =
    [
        nameof(ClaimAssigned), nameof(InformationRequested), nameof(InformationProvided),
        nameof(ClaimSettled), nameof(ClaimRejected),
    ];

    public string Name => "notifications";

    public bool CanHandle(string eventType) => Handled.Contains(eventType);

    public async Task HandleAsync(EventEnvelope envelope, ClaimsDbContext db, CancellationToken ct)
    {
        var claim = await db.Claims.AsNoTracking().Where(c => c.Id == envelope.ClaimId)
                        .Select(c => new { c.Reference, c.ClaimantId })
                        .FirstOrDefaultAsync(ct)
                    ?? throw new InvalidOperationException($"Claim {envelope.ClaimId} for event {envelope.EventId} not found.");
        var reference = claim.Reference;

        var (userId, message) = envelope.EventType switch
        {
            nameof(ClaimAssigned) => (claim.ClaimantId, $"Your claim {reference} is being reviewed"),
            nameof(InformationRequested) => (EventJson.Deserialize<InformationRequested>(envelope).ClaimantId,
                $"More information is needed on {reference}"),
            // The officer who asked; only the assigned officer can request information and there is no reassignment.
            nameof(InformationProvided) => (EventJson.Deserialize<InformationProvided>(envelope).OfficerId,
                $"{reference}: claimant responded"),
            nameof(ClaimSettled) => Settled(EventJson.Deserialize<ClaimSettled>(envelope), reference),
            nameof(ClaimRejected) => Rejected(EventJson.Deserialize<ClaimRejected>(envelope), reference),
            _ => throw new InvalidOperationException($"Unexpected event type {envelope.EventType}."),
        };

        db.Notifications.Add(new Notification
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ClaimId = envelope.ClaimId,
            Message = message,
            CreatedAt = time.GetUtcNow(),
        });
    }

    private static (Guid, string) Settled(ClaimSettled e, string reference) =>
        (e.ClaimantId, string.Format(Gb, "{0} settled for £{1:N2}", reference, Money.FromMinor(e.AmountMinor)));

    private static (Guid, string) Rejected(ClaimRejected e, string reference) =>
        (e.ClaimantId, $"{reference} was rejected: {e.Reason}");
}

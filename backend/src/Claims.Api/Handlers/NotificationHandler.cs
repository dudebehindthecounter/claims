using System.Globalization;
using Claims.Api.Infrastructure.Messaging;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;

namespace Claims.Api.Handlers;

/// <summary>
/// Turns claim events into in-app notifications for the claimant or the officer. Event-carried state: everything a
/// message needs (reference, recipient) is in the event payload, so this consumer never reads the Claims table and only
/// writes its own Notifications table. That keeps it extractable into a separate service.
/// </summary>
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

    public Task HandleAsync(EventEnvelope envelope, ClaimsDbContext db, CancellationToken ct)
    {
        var (userId, message) = envelope.EventType switch
        {
            nameof(ClaimAssigned) => Assigned(EventJson.Deserialize<ClaimAssigned>(envelope)),
            nameof(InformationRequested) => Requested(EventJson.Deserialize<InformationRequested>(envelope)),
            // The officer who asked; only the assigned officer can request information and there is no reassignment.
            nameof(InformationProvided) => Provided(EventJson.Deserialize<InformationProvided>(envelope)),
            nameof(ClaimSettled) => Settled(EventJson.Deserialize<ClaimSettled>(envelope)),
            nameof(ClaimRejected) => Rejected(EventJson.Deserialize<ClaimRejected>(envelope)),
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
        return Task.CompletedTask;
    }

    private static (Guid, string) Assigned(ClaimAssigned e) => (e.ClaimantId, $"Your claim {e.Reference} is being reviewed");

    private static (Guid, string) Requested(InformationRequested e) => (e.ClaimantId, $"More information is needed on {e.Reference}");

    private static (Guid, string) Provided(InformationProvided e) => (e.OfficerId, $"{e.Reference}: claimant responded");

    private static (Guid, string) Settled(ClaimSettled e) =>
        (e.ClaimantId, string.Format(Gb, "{0} settled for £{1:N2}", e.Reference, Money.FromMinor(e.AmountMinor)));

    private static (Guid, string) Rejected(ClaimRejected e) => (e.ClaimantId, $"{e.Reference} was rejected: {e.Reason}");
}

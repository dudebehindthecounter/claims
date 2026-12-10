using Claims.Api.Infrastructure.Persistence;

namespace Claims.Api.Infrastructure.Messaging;

/// <summary>Transport-neutral message for one outbox row. <see cref="EventId"/> is the outbox row id (the dedup key).</summary>
public record EventEnvelope(Guid EventId, string EventType, Guid ClaimId, DateTimeOffset OccurredAt, string Payload)
{
    public static EventEnvelope From(OutboxMessage message) =>
        new(message.Id, message.EventType, message.ClaimId, message.OccurredAt, message.Payload);
}

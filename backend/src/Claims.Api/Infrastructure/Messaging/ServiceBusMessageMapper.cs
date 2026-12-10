using Azure.Messaging.ServiceBus;

namespace Claims.Api.Infrastructure.Messaging;

public static class ServiceBusMessageMapper
{
    /// <summary>
    /// MessageId = EventId (topic duplicate detection drops re-sends after an outbox retry),
    /// SessionId = ClaimId (per-claim ordering), Subject = EventType (subscription filters match on it).
    /// </summary>
    public static ServiceBusMessage ToMessage(EventEnvelope e) => new(EnvelopeSerializer.Serialize(e))
    {
        MessageId = e.EventId.ToString(),
        SessionId = e.ClaimId.ToString(),
        Subject = e.EventType,
        ContentType = "application/json",
    };
}

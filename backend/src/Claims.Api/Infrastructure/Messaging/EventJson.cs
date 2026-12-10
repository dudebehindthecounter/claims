using System.Text.Json;
using System.Text.Json.Serialization;

namespace Claims.Api.Infrastructure.Messaging;

/// <summary>
/// The one serializer configuration for event payloads, shared by the outbox writer (ClaimsDbContext) and the
/// consumers, so producer and consumers cannot drift. Enums are strings, as in the public API.
/// </summary>
public static class EventJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public static T Deserialize<T>(EventEnvelope envelope) =>
        JsonSerializer.Deserialize<T>(envelope.Payload, Options)
        ?? throw new InvalidOperationException($"Event {envelope.EventId} ({envelope.EventType}) has an empty payload.");
}

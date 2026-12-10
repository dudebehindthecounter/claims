using System.Text.Json;

namespace Claims.Api.Infrastructure.Messaging;

/// <summary>Wire format of an <see cref="EventEnvelope"/> on a broker: JSON using the shared <see cref="EventJson.Options"/>.</summary>
public static class EnvelopeSerializer
{
    public static BinaryData Serialize(EventEnvelope e) => BinaryData.FromBytes(JsonSerializer.SerializeToUtf8Bytes(e, EventJson.Options));

    public static EventEnvelope Deserialize(BinaryData body) =>
        JsonSerializer.Deserialize<EventEnvelope>(body.ToMemory().Span, EventJson.Options)
        ?? throw new InvalidOperationException("Message body is empty.");
}

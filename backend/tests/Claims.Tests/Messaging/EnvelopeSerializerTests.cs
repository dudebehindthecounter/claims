using Claims.Api.Infrastructure.Messaging;

namespace Claims.Tests.Messaging;

public class EnvelopeSerializerTests
{
    [Fact]
    public void Envelope_round_trips_through_serializer()
    {
        var e = new EventEnvelope(Guid.NewGuid(), "InformationRequested", Guid.NewGuid(),
            new DateTimeOffset(2026, 12, 10, 9, 30, 15, 123, TimeSpan.FromHours(1)), "{\"Question\":\"Police report, \\\"please\\\"\"}");

        var back = EnvelopeSerializer.Deserialize(EnvelopeSerializer.Serialize(e));

        Assert.Equal(e, back);
    }
}

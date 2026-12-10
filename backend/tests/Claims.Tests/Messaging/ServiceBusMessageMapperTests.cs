using Claims.Api.Infrastructure.Messaging;

namespace Claims.Tests.Messaging;

public class ServiceBusMessageMapperTests
{
    [Fact]
    public void Message_uses_event_id_as_MessageId_claim_id_as_SessionId_and_type_as_Subject()
    {
        var e = new EventEnvelope(Guid.NewGuid(), "ClaimSubmitted", Guid.NewGuid(), DateTimeOffset.UtcNow, "{}");

        var message = ServiceBusMessageMapper.ToMessage(e);

        Assert.Equal(e.EventId.ToString(), message.MessageId);
        Assert.Equal(e.ClaimId.ToString(), message.SessionId);
        Assert.Equal("ClaimSubmitted", message.Subject);
        Assert.Equal("application/json", message.ContentType);
        Assert.Equal(e, EnvelopeSerializer.Deserialize(message.Body));
    }
}

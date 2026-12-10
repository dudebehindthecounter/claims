namespace Claims.Api.Infrastructure.Messaging;

/// <summary>Publishes an envelope to the broker. A completed task means the broker has accepted it.</summary>
public interface IMessageTransport
{
    Task PublishAsync(EventEnvelope envelope, CancellationToken ct);
}

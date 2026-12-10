using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Options;

namespace Claims.Api.Infrastructure.Messaging;

/// <summary>Publishes to the topic. A send failure throws, so the outbox row stays unpublished and is retried.</summary>
public sealed class ServiceBusTransport(ServiceBusClient client, IOptions<ServiceBusOptions> options)
    : IMessageTransport, IAsyncDisposable
{
    private readonly ServiceBusSender _sender = client.CreateSender(options.Value.Topic);

    public Task PublishAsync(EventEnvelope envelope, CancellationToken ct) =>
        _sender.SendMessageAsync(ServiceBusMessageMapper.ToMessage(envelope), ct);

    public ValueTask DisposeAsync() => _sender.DisposeAsync();
}

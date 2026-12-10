using System.Threading.Channels;

namespace Claims.Api.Infrastructure.Messaging;

/// <summary>
/// In-process transport for development and tests: an unbounded channel read by one loop, so envelopes are dispatched
/// one at a time in publish order (per-claim order holds).
/// Limitation: there is no retry or dead-letter. A handler failure is logged and the message is dropped, and the
/// outbox row is already marked published by then. The Service Bus transport provides retry and dead-lettering.
/// </summary>
public sealed class InMemoryTransport(EventDispatcher dispatcher, ILogger<InMemoryTransport> logger)
    : BackgroundService, IMessageTransport
{
    private readonly Channel<EventEnvelope> _channel =
        Channel.CreateUnbounded<EventEnvelope>(new UnboundedChannelOptions { SingleReader = true });

    public Task PublishAsync(EventEnvelope envelope, CancellationToken ct) => _channel.Writer.WriteAsync(envelope, ct).AsTask();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var envelope in _channel.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await dispatcher.DispatchAsync(envelope, stoppingToken);
                }
                catch (Exception e) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(e, "Handling {EventType} {EventId} failed; the in-memory transport drops it",
                        envelope.EventType, envelope.EventId);
                }
            }
        }
        catch (Exception) when (stoppingToken.IsCancellationRequested)
        {
            // Host is stopping: quietly abandon the in-flight message (it is not marked processed).
        }
    }
}

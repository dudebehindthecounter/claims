using System.Threading.Channels;

namespace Claims.Api.Infrastructure.Messaging;

/// <summary>
/// In-process transport for development and tests: an unbounded channel read by one loop, so envelopes are dispatched
/// one at a time in publish order (per-claim order holds).
/// Limitation: the outbox row is marked published as soon as the envelope is in the channel, and there is no retry or
/// dead-letter. A message still in the channel at shutdown, or one whose handler throws, is lost for good. What is
/// recovered: triage, by the startup sweep (Handlers/TriageSweep) that re-triages open Unassessed claims. What is not:
/// the notifications of a dropped message. The Service Bus transport provides retry and dead-lettering.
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
                    // Not retried. A lost ClaimSubmitted is re-triaged by the startup sweep; a lost notification is gone.
                    logger.LogError(e, "Handling {EventType} {EventId} failed; the in-memory transport drops it",
                        envelope.EventType, envelope.EventId);
                }
            }
        }
        catch (Exception) when (stoppingToken.IsCancellationRequested)
        {
            // Host is stopping: the in-flight message and anything still queued are abandoned. Their outbox rows are already
            // marked published, so they are not re-sent; only triage is recovered (by the startup sweep).
        }
    }
}

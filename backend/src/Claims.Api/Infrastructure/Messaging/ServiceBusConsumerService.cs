using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Options;

namespace Claims.Api.Infrastructure.Messaging;

/// <summary>
/// One session processor per subscription. Each message goes only to that subscription's handler. Success completes
/// the message; a failure abandons it, so the broker redelivers it and dead-letters it after MaxDeliveryCount (10).
/// With the idempotent dispatcher this gives effectively-once side effects.
/// </summary>
public sealed class ServiceBusConsumerService(
    ServiceBusClient client,
    IOptions<ServiceBusOptions> options,
    EventDispatcher dispatcher,
    ILogger<ServiceBusConsumerService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var o = options.Value;
        var processors = new List<ServiceBusSessionProcessor>();
        try
        {
            foreach (var (subscription, handlerName) in o.Subscriptions)
            {
                var processor = client.CreateSessionProcessor(o.Topic, subscription, new ServiceBusSessionProcessorOptions
                {
                    AutoCompleteMessages = false,
                    MaxConcurrentSessions = 8,
                    MaxConcurrentCallsPerSession = 1,
                });
                processor.ProcessMessageAsync += args => HandleAsync(args, handlerName);
                processor.ProcessErrorAsync += args =>
                {
                    if (!stoppingToken.IsCancellationRequested)
                        logger.LogError(args.Exception, "Service Bus error on {Entity} ({Source})", args.EntityPath, args.ErrorSource);
                    return Task.CompletedTask;
                };
                processors.Add(processor);
                await processor.StartProcessingAsync(stoppingToken);
            }

            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host is stopping.
        }
        finally
        {
            foreach (var processor in processors)
            {
                try { await processor.StopProcessingAsync(CancellationToken.None); }
                catch (Exception e) { logger.LogDebug(e, "Stopping processor {Entity} failed", processor.EntityPath); }
                await processor.DisposeAsync();
            }
        }
    }

    private async Task HandleAsync(ProcessSessionMessageEventArgs args, string handlerName)
    {
        var message = args.Message;
        try
        {
            var envelope = EnvelopeSerializer.Deserialize(message.Body);
            await dispatcher.DispatchAsync(envelope, args.CancellationToken, onlyHandler: handlerName);
        }
        catch (Exception e) when (!args.CancellationToken.IsCancellationRequested)
        {
            logger.LogError(e, "Handling {Subject} {MessageId} for {Handler} failed (delivery {Count}); abandoning",
                message.Subject, message.MessageId, handlerName, message.DeliveryCount);
            await args.AbandonMessageAsync(message, cancellationToken: CancellationToken.None);
            return;
        }
        // Settlement is outside the dispatch try: a failed complete is not a handler failure and must not trigger an abandon.
        await args.CompleteMessageAsync(message, args.CancellationToken);
    }
}

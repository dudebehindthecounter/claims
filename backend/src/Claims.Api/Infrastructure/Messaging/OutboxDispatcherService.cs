using Claims.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Infrastructure.Messaging;

/// <summary>
/// Relays unpublished outbox rows to the transport, oldest first. A row is marked published only after the transport
/// accepted it (at-least-once; consumers are idempotent). On failure the row stays unpublished, its Attempts count
/// goes up and the batch stops, so a later event for the same claim never overtakes an earlier one. The stop is global:
/// one persistently failing row holds back every claim's events (ADR 11 known limitation; per-claim blocking and parking
/// are future work). Order is OccurredAt, then Id. Commands stamp each attempt with a fresh time and a stale attempt loses
/// the Version check, so (given a non-decreasing clock) OccurredAt follows
/// commit order per claim; the Id tiebreaker (random) only orders events with identical timestamps, which is deterministic
/// per row set but not causal. An insertion-sequence column is the future fix.
/// </summary>
public sealed class OutboxDispatcherService(
    IServiceScopeFactory scopes,
    IMessageTransport transport,
    TimeProvider time,
    IConfiguration configuration,
    ILogger<OutboxDispatcherService> logger) : BackgroundService
{
    public const int BatchSize = 50;

    public async Task<int> PublishPendingAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        var batch = await db.Outbox.Where(o => o.PublishedAt == null)
            .OrderBy(o => o.OccurredAt).ThenBy(o => o.Id).Take(BatchSize).ToListAsync(ct);

        var published = 0;
        foreach (var message in batch)
        {
            try
            {
                await transport.PublishAsync(EventEnvelope.From(message), ct);
            }
            catch (Exception e) when (!ct.IsCancellationRequested)
            {
                message.Attempts++;
                await db.SaveChangesAsync(ct);
                logger.LogWarning(e, "Publishing outbox message {Id} ({EventType}) failed on attempt {Attempts}",
                    message.Id, message.EventType, message.Attempts);
                break;
            }
            message.PublishedAt = time.GetUtcNow();
            await db.SaveChangesAsync(ct); // per row, so a crash re-sends at most one message
            published++;
        }
        return published;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMilliseconds(configuration.GetValue("Messaging:OutboxPollMs", 500));
        // Deliberately real time, not the DI TimeProvider: tests swap that for a fake clock that only moves when read,
        // and a poll loop on it would never tick.
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    while (await PublishPendingAsync(stoppingToken) == BatchSize) { }
                }
                catch (Exception e) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(e, "Outbox dispatch failed; retrying on the next poll");
                }
            }
        }
        catch (Exception) when (stoppingToken.IsCancellationRequested)
        {
            // Host is stopping: an in-flight poll was cancelled. The unsaved rows are picked up on the next start.
        }
    }
}

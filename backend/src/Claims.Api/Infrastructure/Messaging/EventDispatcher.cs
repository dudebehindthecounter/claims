using Claims.Api.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Infrastructure.Messaging;

/// <summary>
/// Delivers an envelope to every interested handler, at most once per (EventId, handler Name).
/// Each handler runs in its own DI scope, and its side effect and the <see cref="ProcessedMessage"/> marker are saved
/// in one SaveChanges (one transaction), so a redelivered message is either fully applied or not at all.
/// An optimistic-concurrency conflict (a command saved the claim between the handler's load and save) is retried in a
/// fresh scope against reloaded state, up to <see cref="MaxAttempts"/> times. Other handler exceptions propagate:
/// the transport decides whether to retry.
/// </summary>
public sealed class EventDispatcher(
    IEnumerable<IEventHandler> handlers,
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<EventDispatcher> logger)
{
    public const int MaxAttempts = 3;
    private const int SqlitePrimaryKeyViolation = 1555; // SQLITE_CONSTRAINT_PRIMARYKEY

    public async Task DispatchAsync(EventEnvelope envelope, CancellationToken ct, string? onlyHandler = null)
    {
        if (onlyHandler is not null && !handlers.Any(h => h.Name == onlyHandler))
            throw new InvalidOperationException($"No handler named '{onlyHandler}' is registered.");
        foreach (var handler in handlers.Where(h => (onlyHandler is null || h.Name == onlyHandler) && h.CanHandle(envelope.EventType)))
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await DispatchToAsync(handler, envelope, ct);
                    break;
                }
                catch (DbUpdateConcurrencyException) when (attempt < MaxAttempts)
                {
                    logger.LogDebug("Concurrency conflict handling {EventType} {EventId} in {Handler}; retrying (attempt {Attempt})",
                        envelope.EventType, envelope.EventId, handler.Name, attempt + 1);
                }
            }
        }
    }

    private async Task DispatchToAsync(IEventHandler handler, EventEnvelope envelope, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        if (await AlreadyProcessedAsync(db, envelope.EventId, handler.Name, ct))
        {
            logger.LogDebug("Skipping {EventType} {EventId} for {Handler}: already processed",
                envelope.EventType, envelope.EventId, handler.Name);
            return;
        }

        await handler.HandleAsync(envelope, db, ct);
        db.ProcessedMessages.Add(new ProcessedMessage
        {
            EventId = envelope.EventId,
            Handler = handler.Name,
            ProcessedAt = time.GetUtcNow(),
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is SqliteException { SqliteExtendedErrorCode: SqlitePrimaryKeyViolation })
        {
            // A concurrent delivery won the race. Its transaction holds the side effect, ours is rolled back.
            db.ChangeTracker.Clear();
            await using var check = scopes.CreateAsyncScope();
            var checkDb = check.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            if (!await AlreadyProcessedAsync(checkDb, envelope.EventId, handler.Name, ct)) throw;
            logger.LogDebug("Concurrent delivery of {EventId} for {Handler}; treated as processed",
                envelope.EventId, handler.Name);
        }
    }

    private static Task<bool> AlreadyProcessedAsync(ClaimsDbContext db, Guid eventId, string handler, CancellationToken ct) =>
        db.ProcessedMessages.AnyAsync(p => p.EventId == eventId && p.Handler == handler, ct);
}

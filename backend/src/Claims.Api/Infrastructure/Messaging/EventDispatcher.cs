using Claims.Api.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Claims.Api.Infrastructure.Messaging;

/// <summary>
/// Delivers an envelope to every interested handler, at most once per (EventId, handler Name).
/// Each handler runs in its own DI scope, and its side effect and the <see cref="ProcessedMessage"/> marker are saved
/// in one SaveChanges (one transaction), so a redelivered message is either fully applied or not at all.
/// Handler exceptions propagate: the transport decides whether to retry.
/// </summary>
public sealed class EventDispatcher(
    IEnumerable<IEventHandler> handlers,
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<EventDispatcher> logger)
{
    private const int SqlitePrimaryKeyViolation = 1555; // SQLITE_CONSTRAINT_PRIMARYKEY

    public async Task DispatchAsync(EventEnvelope envelope, CancellationToken ct)
    {
        foreach (var handler in handlers.Where(h => h.CanHandle(envelope.EventType)))
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            if (await AlreadyProcessedAsync(db, envelope.EventId, handler.Name, ct))
            {
                logger.LogDebug("Skipping {EventType} {EventId} for {Handler}: already processed",
                    envelope.EventType, envelope.EventId, handler.Name);
                continue;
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
    }

    private static Task<bool> AlreadyProcessedAsync(ClaimsDbContext db, Guid eventId, string handler, CancellationToken ct) =>
        db.ProcessedMessages.AnyAsync(p => p.EventId == eventId && p.Handler == handler, ct);
}

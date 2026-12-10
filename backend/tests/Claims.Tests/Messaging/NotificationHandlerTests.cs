using System.Text.Json;
using Claims.Api.Handlers;
using Claims.Api.Infrastructure.Messaging;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Claims.Tests.Messaging;

/// <summary>
/// The notification consumer builds its messages from the event payload alone (event-carried state): the database
/// here has no claims, so any read of the Claims table would fail the test.
/// </summary>
public class NotificationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid ClaimId = Guid.NewGuid();
    private static readonly Guid ClaimantId = Guid.NewGuid();
    private static readonly Guid OfficerId = Guid.NewGuid();

    public static TheoryData<IDomainEvent, Guid, string> Events => new()
    {
        { new ClaimAssigned(ClaimId, Now, OfficerId, ClaimantId, "CLM-ABC"), ClaimantId, "Your claim CLM-ABC is being reviewed" },
        { new InformationRequested(ClaimId, Now, Guid.NewGuid(), ClaimantId, "CLM-ABC", "Photos?"), ClaimantId,
            "More information is needed on CLM-ABC" },
        { new InformationProvided(ClaimId, Now, Guid.NewGuid(), OfficerId, "CLM-ABC"), OfficerId, "CLM-ABC: claimant responded" },
        { new ClaimSettled(ClaimId, Now, ClaimantId, "CLM-ABC", 123_456), ClaimantId, "CLM-ABC settled for £1,234.56" },
        { new ClaimRejected(ClaimId, Now, ClaimantId, "CLM-ABC", "Not covered"), ClaimantId, "CLM-ABC was rejected: Not covered" },
    };

    [Theory]
    [MemberData(nameof(Events))]
    public async Task Notification_is_built_from_payload_without_reading_claims(IDomainEvent evt, Guid recipient, string message)
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        await using var db = new ClaimsDbContext(new DbContextOptionsBuilder<ClaimsDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        // Serialized exactly as the outbox writer does (ClaimsDbContext.CaptureDomainEvents).
        var type = evt.GetType();
        var envelope = new EventEnvelope(Guid.NewGuid(), type.Name, ClaimId, Now, JsonSerializer.Serialize(evt, type, EventJson.Options));

        await new NotificationHandler(new FakeTimeProvider(Now)).HandleAsync(envelope, db, CancellationToken.None);

        var n = Assert.Single(db.ChangeTracker.Entries<Notification>()).Entity;
        Assert.Equal(recipient, n.UserId);
        Assert.Equal(ClaimId, n.ClaimId);
        Assert.Equal(message, n.Message);
    }
}

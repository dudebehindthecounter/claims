using System.Net;
using System.Net.Http.Json;
using Claims.Api.Claims;
using Claims.Api.Infrastructure.Messaging;
using Claims.Api.Infrastructure.Persistence;
using Claims.Api.Notifications;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Claims.Tests.Api;

public class EventPipelineTests : IClassFixture<ClaimsApiFactory>
{
    private readonly ClaimsApiFactory _factory;
    public EventPipelineTests(ClaimsApiFactory factory) => _factory = factory;

    private static SubmitClaimRequest MotorRequest(decimal amount) =>
        new(ClaimType.Motor, Market.UK, "POL-1001", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)),
            "Rear-ended at lights", amount, new MotorDetails("AB12 CDE", false), null);

    private async Task<ClaimDetailDto> SubmitAsAliceAsync(decimal amount)
    {
        var alice = await _factory.ClientForAsync("alice@claimant.demo");
        var response = await alice.PostAsJsonAsync("/api/claims", MotorRequest(amount), ClaimsApiFactory.Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json))!;
    }

    /// <summary>Submits, waits for automatic triage (so later commands do not race it), picks up and requests information.</summary>
    private async Task<ClaimDetailDto> InformationRequestedClaimAsync()
    {
        var created = await SubmitAsAliceAsync(2500m);
        await _factory.WaitForTriageAsync(created.Summary.Id);
        var olivia = await _factory.ClientForAsync("olivia@officer.demo");
        (await olivia.PostAsync($"/api/claims/{created.Summary.Id}/pickup", null)).EnsureSuccessStatusCode();
        (await olivia.PostAsJsonAsync($"/api/claims/{created.Summary.Id}/information-requests",
            new RequestInformationRequest("Please send the police report"), ClaimsApiFactory.Json)).EnsureSuccessStatusCode();
        return created;
    }

    private static async Task<NotificationDto[]> NotificationsAsync(HttpClient client, bool unreadOnly = false) =>
        (await client.GetFromJsonAsync<NotificationDto[]>($"/api/notifications?unreadOnly={unreadOnly}", ClaimsApiFactory.Json))!;

    [Fact]
    public async Task Submitted_claim_is_triaged_asynchronously()
    {
        var created = await SubmitAsAliceAsync(12000m);
        Assert.Equal(ClaimPriority.Unassessed, created.Summary.Priority);
        var alice = await _factory.ClientForAsync("alice@claimant.demo");

        ClaimDetailDto? detail = null;
        await Eventually.AssertAsync(async () =>
        {
            detail = await alice.GetFromJsonAsync<ClaimDetailDto>($"/api/claims/{created.Summary.Id}", ClaimsApiFactory.Json);
            return detail!.Summary.Priority != ClaimPriority.Unassessed;
        });

        Assert.Equal(ClaimPriority.High, detail!.Summary.Priority);
        Assert.Null(detail.Summary.Reserve); // claimants never see the reserve
        Assert.Contains(detail.Timeline, t => t.EventType == "ClaimTriaged");
        var olivia = await _factory.ClientForAsync("olivia@officer.demo");
        var internalView = await olivia.GetFromJsonAsync<ClaimDetailDto>($"/api/claims/{created.Summary.Id}", ClaimsApiFactory.Json);
        Assert.Equal(12000m, internalView!.Summary.Reserve);
    }

    [Fact]
    public async Task Request_info_notifies_claimant()
    {
        var created = await InformationRequestedClaimAsync();
        var alice = await _factory.ClientForAsync("alice@claimant.demo");
        var expected = $"More information is needed on {created.Summary.Reference}";

        await Eventually.AssertAsync(async () => (await NotificationsAsync(alice)).Any(n => n.Message == expected));

        var notification = Assert.Single(await NotificationsAsync(alice), n => n.Message == expected);
        Assert.Equal(created.Summary.Id, notification.ClaimId);
        Assert.False(notification.Read);
    }

    [Fact]
    public async Task Same_envelope_dispatched_twice_creates_one_notification()
    {
        var created = await InformationRequestedClaimAsync();
        var id = created.Summary.Id;
        var expected = $"More information is needed on {created.Summary.Reference}";
        async Task<int> CountAsync()
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            return await db.Notifications.CountAsync(n => n.ClaimId == id && n.Message == expected);
        }
        // Let the pipeline process the real message once first.
        await Eventually.AssertAsync(async () => await CountAsync() == 1);
        OutboxMessage row;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            row = await db.Outbox.AsNoTracking().SingleAsync(o => o.ClaimId == id && o.EventType == "InformationRequested");
        }
        var envelope = new EventEnvelope(row.Id, row.EventType, row.ClaimId, row.OccurredAt, row.Payload);
        var dispatcher = _factory.Services.GetRequiredService<EventDispatcher>();

        await dispatcher.DispatchAsync(envelope, CancellationToken.None);
        await dispatcher.DispatchAsync(envelope, CancellationToken.None);

        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task Outbox_rows_are_marked_published()
    {
        await SubmitAsAliceAsync(500m);

        await Eventually.AssertAsync(async () =>
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            // Triage adds a ClaimTriaged row after the ClaimSubmitted row is published, so check both exist.
            return await db.Outbox.AnyAsync(o => o.EventType == "ClaimTriaged")
                   && await db.Outbox.AllAsync(o => o.PublishedAt != null);
        });
    }

    [Fact]
    public async Task Marking_other_users_notification_read_returns_404()
    {
        var created = await InformationRequestedClaimAsync();
        var alice = await _factory.ClientForAsync("alice@claimant.demo");
        NotificationDto? mine = null;
        await Eventually.AssertAsync(async () =>
        {
            mine = (await NotificationsAsync(alice)).FirstOrDefault(n => n.ClaimId == created.Summary.Id);
            return mine is not null;
        });
        var bob = await _factory.ClientForAsync("bob@claimant.demo");

        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/api/notifications/{mine!.Id}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.PostAsync($"/api/notifications/{Guid.NewGuid()}/read", null)).StatusCode);
        Assert.Contains(await NotificationsAsync(alice, unreadOnly: true), n => n.Id == mine.Id);

        Assert.Equal(HttpStatusCode.NoContent, (await alice.PostAsync($"/api/notifications/{mine.Id}/read", null)).StatusCode);
        Assert.DoesNotContain(await NotificationsAsync(alice, unreadOnly: true), n => n.Id == mine.Id);
        Assert.True(Assert.Single(await NotificationsAsync(alice), n => n.Id == mine.Id).Read);
    }
}

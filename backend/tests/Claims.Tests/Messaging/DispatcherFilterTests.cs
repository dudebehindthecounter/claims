using Claims.Api.Claims;
using Claims.Tests.Api;
using Claims.Api.Infrastructure.Messaging;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Json;

namespace Claims.Tests.Messaging;

public class DispatcherFilterTests : IClassFixture<ClaimsApiFactory>
{
    private readonly ClaimsApiFactory _factory;
    public DispatcherFilterTests(ClaimsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Dispatch_with_onlyHandler_runs_just_that_handler()
    {
        var alice = await _factory.ClientForAsync("alice@claimant.demo");
        var request = new SubmitClaimRequest(ClaimType.Motor, Market.UK, "POL-1001", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)),
            "Rear-ended at lights", 2500m, new MotorDetails("AB12 CDE", false), null);
        var created = (await (await alice.PostAsJsonAsync("/api/claims", request, ClaimsApiFactory.Json))
            .Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json))!;
        var id = created.Summary.Id;
        await _factory.WaitForTriageAsync(id);
        var olivia = await _factory.ClientForAsync("olivia@officer.demo");
        (await olivia.PostAsync($"/api/claims/{id}/pickup", null)).EnsureSuccessStatusCode();
        (await olivia.PostAsJsonAsync($"/api/claims/{id}/information-requests",
            new RequestInformationRequest("Please send the police report"), ClaimsApiFactory.Json)).EnsureSuccessStatusCode();

        async Task<int> CountAsync()
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            return await db.Notifications.CountAsync(n => n.ClaimId == id && n.Message.StartsWith("More information"));
        }
        await Eventually.AssertAsync(async () => await CountAsync() == 1);
        OutboxMessage row;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            row = await db.Outbox.AsNoTracking().SingleAsync(o => o.ClaimId == id && o.EventType == "InformationRequested");
        }
        var dispatcher = _factory.Services.GetRequiredService<EventDispatcher>();

        // A new EventId so idempotency does not mask the filter.
        var fresh = new EventEnvelope(Guid.NewGuid(), row.EventType, row.ClaimId, row.OccurredAt, row.Payload);
        await dispatcher.DispatchAsync(fresh, CancellationToken.None, onlyHandler: "triage");
        Assert.Equal(1, await CountAsync());

        // Control: the same envelope for the notifications handler does create one.
        await dispatcher.DispatchAsync(fresh, CancellationToken.None, onlyHandler: "notifications");
        Assert.Equal(2, await CountAsync());
    }

    [Fact]
    public async Task Dispatch_with_unknown_onlyHandler_throws()
    {
        var dispatcher = _factory.Services.GetRequiredService<EventDispatcher>();
        var e = new EventEnvelope(Guid.NewGuid(), "ClaimSubmitted", Guid.NewGuid(), DateTimeOffset.UtcNow, "{}");
        await Assert.ThrowsAsync<InvalidOperationException>(() => dispatcher.DispatchAsync(e, CancellationToken.None, onlyHandler: "nope"));
    }
}

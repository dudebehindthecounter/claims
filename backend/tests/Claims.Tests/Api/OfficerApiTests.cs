using System.Net;
using System.Net.Http.Json;
using Claims.Api.Claims;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Claims.Tests.Api;

public class OfficerApiTests : IClassFixture<ClaimsApiFactory>
{
    private readonly ClaimsApiFactory _factory;
    public OfficerApiTests(ClaimsApiFactory factory) => _factory = factory;

    private static SubmitClaimRequest MotorRequest(decimal amount) =>
        new(ClaimType.Motor, Market.UK, "POL-1001", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)),
            "Rear-ended at lights", amount, new MotorDetails("AB12 CDE", false), null);

    private static async Task<Guid> SubmitAsAliceAsync(ClaimsApiFactory factory, decimal amount = 2500m)
    {
        var alice = await factory.ClientForAsync("alice@claimant.demo");
        var response = await alice.PostAsJsonAsync("/api/claims", MotorRequest(amount), ClaimsApiFactory.Json);
        response.EnsureSuccessStatusCode();
        var id = (await response.Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json))!.Summary.Id;
        await factory.WaitForTriageAsync(id); // later commands would otherwise race the async triage save (409)
        return id;
    }

    private Task<Guid> SubmitAsAliceAsync(decimal amount = 2500m) => SubmitAsAliceAsync(_factory, amount);

    private static Task<ClaimDetailDto> Detail(HttpResponseMessage r) =>
        r.Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json)!;

    private async Task<HttpClient> PickedUpByOliviaAsync(Guid id)
    {
        var olivia = await _factory.ClientForAsync("olivia@officer.demo");
        Assert.Equal(HttpStatusCode.OK, (await olivia.PostAsync($"/api/claims/{id}/pickup", null)).StatusCode);
        return olivia;
    }

    [Fact]
    public async Task Queue_unassigned_lists_new_claim_and_claimant_gets_403()
    {
        var id = await SubmitAsAliceAsync();
        var olivia = await _factory.ClientForAsync("olivia@officer.demo");

        var page = await olivia.GetFromJsonAsync<PagedResult<ClaimSummaryDto>>(
            "/api/claims?assigned=unassigned&pageSize=100", ClaimsApiFactory.Json);

        Assert.Contains(page!.Items, c => c.Id == id);
        var alice = await _factory.ClientForAsync("alice@claimant.demo");
        Assert.Equal(HttpStatusCode.Forbidden, (await alice.GetAsync("/api/claims")).StatusCode);
    }

    [Fact]
    public async Task Pickup_moves_to_UnderReview_and_assigns_caller()
    {
        var id = await SubmitAsAliceAsync();
        var olivia = await _factory.ClientForAsync("olivia@officer.demo");

        var response = await olivia.PostAsync($"/api/claims/{id}/pickup", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var detail = await Detail(response);
        Assert.Equal(ClaimStatus.UnderReview, detail.Summary.Status);
        Assert.Equal("Olivia", detail.Summary.AssignedOfficerName?.Split(' ')[0]);
        Assert.NotNull(detail.Summary.AssignedOfficerId);
    }

    [Fact]
    public async Task Second_pickup_by_other_officer_returns_409()
    {
        var id = await SubmitAsAliceAsync();
        await PickedUpByOliviaAsync(id);
        var omar = await _factory.ClientForAsync("omar@officer.demo");

        Assert.Equal(HttpStatusCode.Conflict, (await omar.PostAsync($"/api/claims/{id}/pickup", null)).StatusCode);
    }

    [Fact]
    public async Task Parallel_pickups_exactly_one_succeeds()
    {
        var id = await SubmitAsAliceAsync();
        var olivia = await _factory.ClientForAsync("olivia@officer.demo");
        var omar = await _factory.ClientForAsync("omar@officer.demo");

        var results = await Task.WhenAll(
            olivia.PostAsync($"/api/claims/{id}/pickup", null),
            omar.PostAsync($"/api/claims/{id}/pickup", null));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict],
            results.Select(r => r.StatusCode).OrderBy(s => (int)s).ToArray());
    }

    [Fact]
    public async Task Request_info_then_claimant_responds_returns_to_UnderReview()
    {
        var id = await SubmitAsAliceAsync();
        var olivia = await PickedUpByOliviaAsync(id);

        var asked = await olivia.PostAsJsonAsync($"/api/claims/{id}/information-requests",
            new RequestInformationRequest("Please send the police report"), ClaimsApiFactory.Json);
        Assert.Equal(HttpStatusCode.Created, asked.StatusCode);
        var askedDetail = await Detail(asked);
        Assert.Equal(ClaimStatus.InformationRequested, askedDetail.Summary.Status);

        var alice = await _factory.ClientForAsync("alice@claimant.demo");
        var responded = await alice.PostAsJsonAsync(
            $"/api/claims/{id}/information-requests/{askedDetail.InformationRequests[0].Id}/response",
            new RespondRequest("Attached"), ClaimsApiFactory.Json);

        Assert.Equal(HttpStatusCode.OK, responded.StatusCode);
        Assert.Equal(ClaimStatus.UnderReview, (await Detail(responded)).Summary.Status);
    }

    [Fact]
    public async Task Claimant_responding_on_other_claimants_claim_gets_404()
    {
        var id = await SubmitAsAliceAsync();
        var olivia = await PickedUpByOliviaAsync(id);
        var asked = await Detail(await olivia.PostAsJsonAsync($"/api/claims/{id}/information-requests",
            new RequestInformationRequest("Question?"), ClaimsApiFactory.Json));

        var bob = await _factory.ClientForAsync("bob@claimant.demo");
        var response = await bob.PostAsJsonAsync(
            $"/api/claims/{id}/information-requests/{asked.InformationRequests[0].Id}/response",
            new RespondRequest("Not mine"), ClaimsApiFactory.Json);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Settle_by_non_assigned_officer_returns_409()
    {
        var id = await SubmitAsAliceAsync();
        await PickedUpByOliviaAsync(id);
        var omar = await _factory.ClientForAsync("omar@officer.demo");

        var response = await omar.PostAsJsonAsync($"/api/claims/{id}/settle", new SettleRequest(100m, null), ClaimsApiFactory.Json);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Settle_above_claimed_returns_400()
    {
        var id = await SubmitAsAliceAsync(1000m);
        var olivia = await PickedUpByOliviaAsync(id);

        var response = await olivia.PostAsJsonAsync($"/api/claims/{id}/settle", new SettleRequest(1000.01m, null), ClaimsApiFactory.Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Settle_closes_claim_and_reserve_is_zero()
    {
        var id = await SubmitAsAliceAsync(1000m);
        var olivia = await PickedUpByOliviaAsync(id);
        var reserve = await olivia.PutAsJsonAsync($"/api/claims/{id}/reserve", new AdjustReserveRequest(800m), ClaimsApiFactory.Json);
        Assert.Equal(800m, (await Detail(reserve)).Summary.Reserve);

        var response = await olivia.PostAsJsonAsync($"/api/claims/{id}/settle", new SettleRequest(900m, "Agreed"), ClaimsApiFactory.Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var detail = await Detail(response);
        Assert.Equal(ClaimStatus.Settled, detail.Summary.Status);
        Assert.Equal(900m, detail.SettledAmount);
        Assert.Equal(0m, detail.Summary.Reserve);
    }

    [Fact]
    public async Task Reject_without_reason_returns_400()
    {
        var id = await SubmitAsAliceAsync();
        var olivia = await PickedUpByOliviaAsync(id);

        var response = await olivia.PostAsJsonAsync($"/api/claims/{id}/reject", new RejectRequest(" "), ClaimsApiFactory.Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<Guid> ReserveAdjustedClaimAsync()
    {
        var id = await SubmitAsAliceAsync(2500m);
        var olivia = await PickedUpByOliviaAsync(id);
        Assert.Equal(HttpStatusCode.OK,
            (await olivia.PutAsJsonAsync($"/api/claims/{id}/reserve", new AdjustReserveRequest(800m), ClaimsApiFactory.Json)).StatusCode);
        return id;
    }

    [Fact]
    public async Task Claimant_detail_hides_reserve_and_reserve_timeline()
    {
        var id = await ReserveAdjustedClaimAsync();
        var alice = await _factory.ClientForAsync("alice@claimant.demo");

        var detail = (await alice.GetFromJsonAsync<ClaimDetailDto>($"/api/claims/{id}", ClaimsApiFactory.Json))!;

        Assert.Null(detail.Summary.Reserve);
        Assert.DoesNotContain(detail.Timeline, t => t.EventType == nameof(ReserveAdjusted));
        Assert.DoesNotContain(detail.Timeline, t => t.Summary.Contains("reserve", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(detail.Timeline, t => t.EventType == nameof(ClaimTriaged) && t.Summary == "Claim assessed");
    }

    [Fact]
    public async Task Claimant_mine_list_hides_reserve()
    {
        var id = await ReserveAdjustedClaimAsync();
        var alice = await _factory.ClientForAsync("alice@claimant.demo");

        var mine = (await alice.GetFromJsonAsync<ClaimSummaryDto[]>("/api/claims/mine", ClaimsApiFactory.Json))!;

        Assert.Contains(mine, c => c.Id == id);
        Assert.All(mine, c => Assert.Null(c.Reserve));
    }

    [Fact]
    public async Task Officer_detail_still_shows_reserve()
    {
        var id = await ReserveAdjustedClaimAsync();
        var olivia = await _factory.ClientForAsync("olivia@officer.demo");

        var detail = (await olivia.GetFromJsonAsync<ClaimDetailDto>($"/api/claims/{id}", ClaimsApiFactory.Json))!;
        var queue = (await olivia.GetFromJsonAsync<PagedResult<ClaimSummaryDto>>(
            "/api/claims?assigned=me&pageSize=100", ClaimsApiFactory.Json))!;

        Assert.Equal(800m, detail.Summary.Reserve);
        Assert.Contains(detail.Timeline, t => t.Summary == "Reserve adjusted from £2,500.00 to £800.00");
        Assert.Contains(detail.Timeline, t => t.EventType == nameof(ClaimTriaged) && t.Summary.Contains("reserve £2,500.00"));
        Assert.Equal(800m, queue.Items.Single(c => c.Id == id).Reserve);
    }

    [Fact]
    public async Task Queue_open_filter_excludes_closed_claims()
    {
        using var factory = new ClaimsApiFactory();
        var open = await SubmitAsAliceAsync(factory, 500m);
        var closed = await SubmitAsAliceAsync(factory, 600m);
        var olivia = await factory.ClientForAsync("olivia@officer.demo");
        foreach (var id in new[] { open, closed })
            Assert.Equal(HttpStatusCode.OK, (await olivia.PostAsync($"/api/claims/{id}/pickup", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await olivia.PostAsJsonAsync($"/api/claims/{closed}/settle",
            new SettleRequest(100m, null), ClaimsApiFactory.Json)).StatusCode);

        var openOnly = (await olivia.GetFromJsonAsync<PagedResult<ClaimSummaryDto>>(
            "/api/claims?assigned=me&open=true", ClaimsApiFactory.Json))!;
        var all = (await olivia.GetFromJsonAsync<PagedResult<ClaimSummaryDto>>(
            "/api/claims?assigned=me", ClaimsApiFactory.Json))!;

        Assert.Equal([open], openOnly.Items.Select(c => c.Id).ToArray());
        Assert.Equal(1, openOnly.Total);
        Assert.Equal(2, all.Total);
    }

    [Fact]
    public void Age_of_a_closed_claim_stops_at_ClosedAt()
    {
        var submitted = new DateTimeOffset(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);
        var officer = Guid.NewGuid();
        var claim = Claim.Submit(new NewClaim(Guid.NewGuid(), ClaimType.Motor, Market.UK, "POL-1", new DateOnly(2026, 10, 30),
            "x", 10_000, new MotorDetails("AB12 CDE", false), null), submitted);
        claim.PickUp(officer, submitted);
        claim.Settle(officer, 5_000, null, submitted.AddDays(3));

        var later = submitted.AddDays(30);
        Assert.Equal(3, ClaimQueries.ToSummary(claim, null, later, includeReserve: true).AgeDays);

        var stillOpen = Claim.Submit(new NewClaim(Guid.NewGuid(), ClaimType.Motor, Market.UK, "POL-2", new DateOnly(2026, 10, 30),
            "x", 10_000, new MotorDetails("AB12 CDE", false), null), submitted);
        Assert.Equal(30, ClaimQueries.ToSummary(stillOpen, null, later, includeReserve: true).AgeDays);
    }

    [Fact]
    public async Task Queue_orders_high_priority_first()
    {
        // Own factory so only these claims are in the queue.
        using var factory = new ClaimsApiFactory();
        var normal = await SubmitAsAliceAsync(factory, 500m);   // older, Normal
        var high = await SubmitAsAliceAsync(factory, 12000m);   // newer, High (>= GBP 10,000)
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            foreach (var claim in await db.Claims.ToListAsync())
            {
                var (priority, reserve) = TriagePolicy.Assess(claim);
                claim.ApplyTriage(priority, reserve, DateTimeOffset.UtcNow); // idempotent
            }
            await db.SaveChangesAsync();
        }
        var olivia = await factory.ClientForAsync("olivia@officer.demo");

        var page = await olivia.GetFromJsonAsync<PagedResult<ClaimSummaryDto>>("/api/claims", ClaimsApiFactory.Json);

        Assert.Equal([high, normal], page!.Items.Select(c => c.Id).ToArray());
        Assert.Equal(2, page.Total);
    }
}

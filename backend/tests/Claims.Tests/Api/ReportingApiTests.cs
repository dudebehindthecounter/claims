using System.Net;
using System.Net.Http.Json;
using Claims.Api.Claims;
using Claims.Api.Infrastructure.Persistence;
using Claims.Api.Reporting;
using Claims.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Claims.Tests.Api;

public class ReportingApiTests
{
    private static async Task<Guid> SubmitAsync(ClaimsApiFactory f, decimal amount, string claimant = "alice@claimant.demo")
    {
        var client = await f.ClientForAsync(claimant);
        var request = new SubmitClaimRequest(ClaimType.Motor, Market.UK, "POL-1001", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)),
            "Rear-ended at lights", amount, new MotorDetails("AB12 CDE", false), null);
        var response = await client.PostAsJsonAsync("/api/claims", request, ClaimsApiFactory.Json);
        response.EnsureSuccessStatusCode();
        var id = (await response.Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json))!.Summary.Id;
        await f.WaitForTriageAsync(id); // later commands would otherwise race the async triage save (409)
        return id;
    }

    /// <summary>Idempotent, so it stays correct whether or not automatic triage has already run.</summary>
    private static async Task TriageAsync(ClaimsApiFactory f, params Guid[] ids)
    {
        await using var scope = f.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
        foreach (var id in ids)
        {
            var claim = await db.Claims.Include(c => c.InformationRequests).SingleAsync(c => c.Id == id);
            var (priority, reserve) = TriagePolicy.Assess(claim);
            claim.ApplyTriage(priority, reserve, f.Clock.GetUtcNow());
        }
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Liability_sums_reserves_of_open_claims_only_to_the_penny()
    {
        using var f = new ClaimsApiFactory();
        var a = await SubmitAsync(f, 1000.01m);
        var b = await SubmitAsync(f, 2000.00m);
        var c = await SubmitAsync(f, 500.00m);
        await TriageAsync(f, a, b, c);
        var olivia = await f.ClientForAsync("olivia@officer.demo");
        (await olivia.PostAsync($"/api/claims/{c}/pickup", null)).EnsureSuccessStatusCode();
        (await olivia.PostAsJsonAsync($"/api/claims/{c}/settle", new SettleRequest(400m, null), ClaimsApiFactory.Json)).EnsureSuccessStatusCode();

        var summary = await olivia.GetFromJsonAsync<LiabilitySummaryDto>("/api/liability/summary", ClaimsApiFactory.Json);

        Assert.NotNull(summary);
        Assert.Equal("GBP", summary.ReportingCurrency);
        Assert.Equal(2, summary.OpenClaims);
        Assert.Equal(3000.01m, summary.OutstandingReserve);
        Assert.Equal(3000.01m, summary.OutstandingClaimed);
        Assert.Equal(1, summary.SettledLast30Days);
        Assert.Equal(400m, summary.SettledAmountLast30Days);
        Assert.Equal(6, summary.ByMarket.Count);
        var uk = Assert.Single(summary.ByMarket, m => m.Key == "UK");
        Assert.Equal(2, uk.OpenClaims);
        Assert.Equal(3000.01m, uk.OutstandingReserve);
        Assert.All(summary.ByMarket.Where(m => m.Key != "UK"), m => Assert.Equal(0, m.OpenClaims));
        Assert.Equal(2, summary.ByType.Count);
        Assert.Equal(3, summary.ByStatus.Count);
    }

    [Fact]
    public async Task Workload_me_counts_over_sla_after_15_days()
    {
        using var f = new ClaimsApiFactory();
        var id = await SubmitAsync(f, 2500m);
        var olivia = await f.ClientForAsync("olivia@officer.demo");
        (await olivia.PostAsync($"/api/claims/{id}/pickup", null)).EnsureSuccessStatusCode();
        var before = await olivia.GetFromJsonAsync<MyWorkloadDto>("/api/workload/me", ClaimsApiFactory.Json);
        Assert.Equal(0, before!.OverSla);

        f.Clock.Advance(TimeSpan.FromDays(15));
        olivia = await f.ClientForAsync("olivia@officer.demo");
        var after = await olivia.GetFromJsonAsync<MyWorkloadDto>("/api/workload/me", ClaimsApiFactory.Json);

        Assert.Equal(1, after!.OpenAssigned);
        Assert.Equal(1, after.UnderReview);
        Assert.Equal(1, after.OverSla);
        Assert.Equal(15, after.OldestOpenAgeDays);
        Assert.Null(after.AvgDaysToClose);
    }

    [Fact]
    public async Task Team_workload_lists_both_officers_and_unassigned_count()
    {
        using var f = new ClaimsApiFactory();
        var picked = await SubmitAsync(f, 1000m);
        await SubmitAsync(f, 1500m);
        var olivia = await f.ClientForAsync("olivia@officer.demo");
        (await olivia.PostAsync($"/api/claims/{picked}/pickup", null)).EnsureSuccessStatusCode();

        var team = await olivia.GetFromJsonAsync<TeamWorkloadDto>("/api/workload/team", ClaimsApiFactory.Json);

        Assert.Equal(1, team!.Unassigned);
        Assert.Equal(0, team.OldestUnassignedAgeDays);
        Assert.Equal(2, team.Officers.Count);
        Assert.Equal(1, Assert.Single(team.Officers, o => o.Name.StartsWith("Olivia")).OpenAssigned);
        Assert.Equal(0, Assert.Single(team.Officers, o => o.Name.StartsWith("Omar")).OpenAssigned);
    }

    [Theory]
    [InlineData("/api/workload/me")]
    [InlineData("/api/workload/team")]
    [InlineData("/api/liability/summary")]
    public async Task Reporting_as_claimant_returns_403(string url)
    {
        using var f = new ClaimsApiFactory();
        var alice = await f.ClientForAsync("alice@claimant.demo");

        Assert.Equal(HttpStatusCode.Forbidden, (await alice.GetAsync(url)).StatusCode);
    }
}

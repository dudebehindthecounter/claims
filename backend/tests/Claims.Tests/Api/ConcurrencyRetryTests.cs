using System.Net;
using System.Net.Http.Json;
using Claims.Api.Claims;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;

namespace Claims.Tests.Api;

/// <summary>
/// Deterministic optimistic-concurrency races between async triage and commands. The interceptor makes another writer
/// save the claim between an operation's load and its save, which is the window a real race hits.
/// </summary>
public class ConcurrencyRetryTests
{
    private static async Task<ClaimDetailDto> SubmitAsAliceAsync(ClaimsApiFactory f, decimal amount)
    {
        var alice = await f.ClientForAsync("alice@claimant.demo");
        var request = new SubmitClaimRequest(ClaimType.Motor, Market.UK, "POL-1001", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)),
            "Rear-ended at lights", amount, new MotorDetails("AB12 CDE", false), null);
        var response = await alice.PostAsJsonAsync("/api/claims", request, ClaimsApiFactory.Json);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json))!;
    }

    [Fact]
    public async Task Command_immediately_after_submit_still_gets_triaged()
    {
        using var f = new InterleavingFactory();
        // The first claim update is the triage save: an officer pickup lands between triage's load and its save.
        f.Interceptor.ArmOnce(id => f.InterleaveAsync(id, c => c.PickUp(SeedData.OliviaId, f.Clock.GetUtcNow())));

        var created = await SubmitAsAliceAsync(f, 12000m);
        var olivia = await f.ClientForAsync("olivia@officer.demo");

        ClaimDetailDto? detail = null;
        await Eventually.AssertAsync(async () =>
        {
            detail = await olivia.GetFromJsonAsync<ClaimDetailDto>($"/api/claims/{created.Summary.Id}", ClaimsApiFactory.Json);
            return detail!.Summary.Priority != ClaimPriority.Unassessed;
        });
        Assert.True(f.Interceptor.Fired);
        Assert.Equal(ClaimPriority.High, detail!.Summary.Priority);
        Assert.Equal(12000m, detail.Summary.Reserve);
        Assert.Equal(ClaimStatus.UnderReview, detail.Summary.Status); // the pickup that won the race is kept
        Assert.Equal(SeedData.OliviaId, detail.Summary.AssignedOfficerId);
    }

    [Fact]
    public async Task Command_that_loses_a_race_to_triage_is_retried_once()
    {
        using var f = new InterleavingFactory();
        var created = await SubmitAsAliceAsync(f, 2500m);
        await f.WaitForTriageAsync(created.Summary.Id);
        var olivia = await f.ClientForAsync("olivia@officer.demo");
        // Another writer bumps the claim's Version between the pickup's load and its save.
        f.Interceptor.ArmOnce(id => f.InterleaveAsync(id,
            c => c.RecordDocument(SeedData.AliceId, Guid.NewGuid(), "late.pdf", f.Clock.GetUtcNow())));

        var response = await olivia.PostAsync($"/api/claims/{created.Summary.Id}/pickup", null);

        Assert.True(f.Interceptor.Fired);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var detail = (await response.Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json))!;
        Assert.Equal(ClaimStatus.UnderReview, detail.Summary.Status);
        Assert.Contains(detail.Timeline, t => t.Summary == "Document uploaded: late.pdf");
    }

    [Fact]
    public async Task Retried_command_takes_a_fresh_timestamp()
    {
        using var f = new InterleavingFactory();
        var created = await SubmitAsAliceAsync(f, 2500m);
        await f.WaitForTriageAsync(created.Summary.Id);
        var olivia = await f.ClientForAsync("olivia@officer.demo");
        f.Interceptor.ArmOnce(id => f.InterleaveAsync(id,
            c => c.RecordDocument(SeedData.AliceId, Guid.NewGuid(), "late.pdf", f.Clock.GetUtcNow())));

        var response = await olivia.PostAsync($"/api/claims/{created.Summary.Id}/pickup", null);

        Assert.True(f.Interceptor.Fired);
        var detail = (await response.Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json))!;
        var interleaved = Assert.Single(detail.Timeline, t => t.EventType == nameof(DocumentUploaded));
        var assigned = Assert.Single(detail.Timeline, t => t.EventType == nameof(ClaimAssigned));
        // The retry committed after the interleaved write, so its event must not be stamped earlier than it.
        Assert.True(assigned.OccurredAt > interleaved.OccurredAt,
            $"ClaimAssigned at {assigned.OccurredAt:O} precedes the earlier commit at {interleaved.OccurredAt:O}");
    }
}

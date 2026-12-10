using System.Net;
using System.Net.Http.Json;
using Claims.Api.Claims;
using Claims.Domain;

namespace Claims.Tests.Api;

public class ClaimantApiTests : IClassFixture<ClaimsApiFactory>
{
    private readonly ClaimsApiFactory _factory;
    public ClaimantApiTests(ClaimsApiFactory factory) => _factory = factory;

    private static SubmitClaimRequest MotorRequest(decimal amount = 2500.00m) =>
        new(ClaimType.Motor, Market.UK, "POL-1001", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)),
            "Rear-ended at lights", amount, new MotorDetails("AB12 CDE", false), null);

    private static Task<HttpResponseMessage> Submit(HttpClient c, SubmitClaimRequest r) =>
        c.PostAsJsonAsync("/api/claims", r, ClaimsApiFactory.Json);

    [Fact]
    public async Task Submit_motor_claim_returns_201_with_Submitted_status_and_reference()
    {
        var client = await _factory.ClientForAsync("alice@claimant.demo");
        var response = await Submit(client, MotorRequest());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var detail = await response.Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json);
        Assert.NotNull(detail);
        Assert.Equal($"/api/claims/{detail.Summary.Id}", response.Headers.Location?.OriginalString);
        Assert.StartsWith("CLM-", detail.Summary.Reference);
        Assert.Equal(ClaimStatus.Submitted, detail.Summary.Status);
        Assert.Equal(2500.00m, detail.Summary.ClaimedAmount);
    }

    [Fact]
    public async Task Submit_with_three_decimal_amount_returns_400()
    {
        var client = await _factory.ClientForAsync("alice@claimant.demo");
        var response = await Submit(client, MotorRequest(10.125m));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Submit_property_claim_without_property_details_returns_400()
    {
        var client = await _factory.ClientForAsync("alice@claimant.demo");
        var request = MotorRequest() with { Type = ClaimType.Property, Motor = null, Property = null };
        var response = await Submit(client, request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Submit_with_unknown_enum_string_returns_400()
    {
        var client = await _factory.ClientForAsync("alice@claimant.demo");
        var body = new StringContent("""{"type":"Boat","market":"UK"}""", System.Text.Encoding.UTF8, "application/json");
        var response = await client.PostAsync("/api/claims", body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Submit_as_officer_returns_403()
    {
        var client = await _factory.ClientForAsync("olivia@officer.demo");
        var response = await Submit(client, MotorRequest());
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Mine_returns_only_callers_claims()
    {
        // Own factory so other tests' claims do not interfere.
        using var factory = new ClaimsApiFactory();
        var alice = await factory.ClientForAsync("alice@claimant.demo");
        var bob = await factory.ClientForAsync("bob@claimant.demo");
        Assert.Equal(HttpStatusCode.Created, (await Submit(alice, MotorRequest(100m))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Submit(alice, MotorRequest(200m))).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Submit(bob, MotorRequest(300m))).StatusCode);

        var mine = await alice.GetFromJsonAsync<ClaimSummaryDto[]>("/api/claims/mine", ClaimsApiFactory.Json);

        Assert.NotNull(mine);
        Assert.Equal(2, mine.Length);
        Assert.Equal(200m, mine[0].ClaimedAmount); // newest first
    }

    [Fact]
    public async Task Detail_of_other_claimants_claim_returns_404()
    {
        var alice = await _factory.ClientForAsync("alice@claimant.demo");
        var bob = await _factory.ClientForAsync("bob@claimant.demo");
        var created = await (await Submit(alice, MotorRequest())).Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json);

        var response = await bob.GetAsync($"/api/claims/{created!.Summary.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Detail_includes_submitted_timeline_entry()
    {
        var alice = await _factory.ClientForAsync("alice@claimant.demo");
        var created = await (await Submit(alice, MotorRequest())).Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json);

        var detail = await alice.GetFromJsonAsync<ClaimDetailDto>($"/api/claims/{created!.Summary.Id}", ClaimsApiFactory.Json);

        Assert.Contains(detail!.Timeline, t => t.EventType == "ClaimSubmitted");
    }

    [Fact]
    public async Task Submit_with_numeric_enum_returns_400()
    {
        var client = await _factory.ClientForAsync("alice@claimant.demo");
        var body = new StringContent("""{"type":99,"market":"UK"}""", System.Text.Encoding.UTF8, "application/json");
        var response = await client.PostAsync("/api/claims", body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}

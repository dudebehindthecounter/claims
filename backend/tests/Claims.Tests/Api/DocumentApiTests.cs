using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Claims.Api.Claims;
using Claims.Domain;

namespace Claims.Tests.Api;

public class DocumentApiTests : IClassFixture<ClaimsApiFactory>
{
    private static readonly byte[] Pdf = "%PDF-1.4\n%test\n"u8.ToArray();
    private readonly ClaimsApiFactory _factory;
    public DocumentApiTests(ClaimsApiFactory factory) => _factory = factory;

    private async Task<Guid> SubmitAsAliceAsync()
    {
        var alice = await _factory.ClientForAsync("alice@claimant.demo");
        var request = new SubmitClaimRequest(ClaimType.Motor, Market.UK, "POL-1001",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)), "Rear-ended", 1000m, new MotorDetails("AB12 CDE", false), null);
        var response = await alice.PostAsJsonAsync("/api/claims", request, ClaimsApiFactory.Json);
        response.EnsureSuccessStatusCode();
        var id = (await response.Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json))!.Summary.Id;
        await _factory.WaitForTriageAsync(id); // uploads and commands would otherwise race the async triage save (409)
        return id;
    }

    private static MultipartFormDataContent Form(byte[] bytes, string fileName, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { file, "file", fileName } };
    }

    [Fact]
    public async Task Owner_uploads_pdf_and_it_appears_in_detail()
    {
        var id = await SubmitAsAliceAsync();
        var alice = await _factory.ClientForAsync("alice@claimant.demo");

        var response = await alice.PostAsync($"/api/claims/{id}/documents", Form(Pdf, "report.pdf", "application/pdf"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var doc = (await response.Content.ReadFromJsonAsync<DocumentDto>(ClaimsApiFactory.Json))!;
        Assert.Equal("report.pdf", doc.FileName);
        Assert.Equal(Pdf.Length, doc.SizeBytes);
        var detail = await alice.GetFromJsonAsync<ClaimDetailDto>($"/api/claims/{id}", ClaimsApiFactory.Json);
        Assert.Contains(detail!.Documents, d => d.Id == doc.Id);
        Assert.Contains(detail.Timeline, t => t.Summary.Contains("report.pdf"));

        var download = await alice.GetAsync($"/api/claims/{id}/documents/{doc.Id}");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(Pdf, await download.Content.ReadAsByteArrayAsync());
        var olivia = await _factory.ClientForAsync("olivia@officer.demo");
        Assert.Equal(HttpStatusCode.OK, (await olivia.GetAsync($"/api/claims/{id}/documents/{doc.Id}")).StatusCode);
    }

    [Fact]
    public async Task Upload_traversal_filename_is_stored_as_basename()
    {
        var id = await SubmitAsAliceAsync();
        var alice = await _factory.ClientForAsync("alice@claimant.demo");

        var response = await alice.PostAsync($"/api/claims/{id}/documents", Form(Pdf, "../../evil.pdf", "application/pdf"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("evil.pdf", (await response.Content.ReadFromJsonAsync<DocumentDto>(ClaimsApiFactory.Json))!.FileName);
    }

    [Fact]
    public async Task Upload_exe_bytes_named_pdf_returns_400()
    {
        var id = await SubmitAsAliceAsync();
        var alice = await _factory.ClientForAsync("alice@claimant.demo");

        var response = await alice.PostAsync($"/api/claims/{id}/documents", Form("MZ\x90\0\x03"u8.ToArray(), "x.pdf", "application/pdf"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Upload_over_10MB_returns_400()
    {
        var id = await SubmitAsAliceAsync();
        var alice = await _factory.ClientForAsync("alice@claimant.demo");
        var big = new byte[10 * 1024 * 1024 + 1];
        Pdf.CopyTo(big, 0);

        var response = await alice.PostAsync($"/api/claims/{id}/documents", Form(big, "big.pdf", "application/pdf"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Other_claimant_upload_and_download_return_404()
    {
        var id = await SubmitAsAliceAsync();
        var alice = await _factory.ClientForAsync("alice@claimant.demo");
        var doc = (await (await alice.PostAsync($"/api/claims/{id}/documents", Form(Pdf, "a.pdf", "application/pdf")))
            .Content.ReadFromJsonAsync<DocumentDto>(ClaimsApiFactory.Json))!;
        var bob = await _factory.ClientForAsync("bob@claimant.demo");

        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/api/claims/{id}/documents", Form(Pdf, "b.pdf", "application/pdf"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/claims/{id}/documents/{doc.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await alice.GetAsync($"/api/claims/{id}/documents/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Upload_to_settled_claim_returns_409()
    {
        var id = await SubmitAsAliceAsync();
        var olivia = await _factory.ClientForAsync("olivia@officer.demo");
        Assert.Equal(HttpStatusCode.OK, (await olivia.PostAsync($"/api/claims/{id}/pickup", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await olivia.PostAsJsonAsync($"/api/claims/{id}/settle", new SettleRequest(500m, null), ClaimsApiFactory.Json)).StatusCode);
        var alice = await _factory.ClientForAsync("alice@claimant.demo");

        var response = await alice.PostAsync($"/api/claims/{id}/documents", Form(Pdf, "late.pdf", "application/pdf"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}

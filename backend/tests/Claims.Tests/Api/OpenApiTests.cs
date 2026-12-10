using System.Text.Json;

namespace Claims.Tests.Api;

public class OpenApiTests : IClassFixture<ClaimsApiFactory>
{
    private readonly ClaimsApiFactory _factory;

    public OpenApiTests(ClaimsApiFactory factory) => _factory = factory;

    private async Task<JsonDocument> GetDocumentAsync()
    {
        var response = await _factory.CreateClient().GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OpenApi_document_lists_core_paths()
    {
        var response = await _factory.CreateClient().GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync();

        Assert.Contains("\"/api/claims\"", json);
        Assert.Contains("\"/api/claims/{id}/pickup\"", json);
        Assert.Contains("\"/api/liability/summary\"", json);

        using var doc = JsonDocument.Parse(json);
        var schemes = doc.RootElement.GetProperty("components").GetProperty("securitySchemes");
        Assert.True(schemes.TryGetProperty("bearer", out var bearer));
        Assert.Equal("http", bearer.GetProperty("type").GetString());
        Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());
    }

    [Fact]
    public async Task OpenApi_document_serializes_enums_as_strings()
    {
        using var doc = await GetDocumentAsync();
        var status = doc.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("ClaimStatus");

        Assert.Equal("string", status.GetProperty("type").GetString());
        Assert.Contains(status.GetProperty("enum").EnumerateArray(), e => e.GetString() == "UnderReview");
    }

    [Fact]
    public async Task OpenApi_document_marks_only_login_and_health_as_anonymous()
    {
        using var doc = await GetDocumentAsync();
        var paths = doc.RootElement.GetProperty("paths");

        Assert.True(paths.GetProperty("/api/claims/{id}/pickup").GetProperty("post").TryGetProperty("security", out _));
        Assert.False(paths.GetProperty("/api/auth/login").GetProperty("post").TryGetProperty("security", out _));
        Assert.False(paths.GetProperty("/health").GetProperty("get").TryGetProperty("security", out _));
    }
}

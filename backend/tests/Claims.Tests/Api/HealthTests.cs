using System.Net;

namespace Claims.Tests.Api;

public class HealthTests : IClassFixture<ClaimsApiFactory>
{
    private readonly ClaimsApiFactory _factory;

    public HealthTests(ClaimsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Get_health_returns_200()
    {
        var response = await _factory.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

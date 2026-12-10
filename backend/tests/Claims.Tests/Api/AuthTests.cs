using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Claims.Api.Auth;
using Claims.Domain;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Claims.Tests.Api;

public class AuthTests : IClassFixture<ClaimsApiFactory>
{
    private readonly ClaimsApiFactory _factory;

    public AuthTests(ClaimsApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Login_known_email_returns_token_and_role()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest("olivia@officer.demo"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("token").GetString()));
        Assert.Equal("ClaimsOfficer", json.RootElement.GetProperty("user").GetProperty("role").GetString());
    }

    [Fact]
    public async Task Login_unknown_email_returns_401()
    {
        var response = await _factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest("nobody@nowhere.test"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_without_token_returns_401()
    {
        var response = await _factory.CreateClient().GetAsync("/api/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_with_token_returns_user()
    {
        var client = await _factory.ClientForAsync("alice@claimant.demo");

        var me = await client.GetFromJsonAsync<UserDto>("/api/me", ClaimsApiFactory.Json);

        Assert.NotNull(me);
        Assert.Equal("alice@claimant.demo", me.Email);
        Assert.Equal(UserRole.Claimant, me.Role);
    }

    [Fact]
    public async Task Tokens_use_the_injected_TimeProvider()
    {
        var future = new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
        using var factory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
            s.Replace(ServiceDescriptor.Singleton<TimeProvider>(new FixedTimeProvider(future)))));

        var client = await factory.ClientForAsync("bob@claimant.demo");
        var response = await client.GetAsync("/api/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Expired_token_returns_401()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));
        using var factory = WithClock(clock);
        var client = await factory.ClientForAsync("alice@claimant.demo");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/me")).StatusCode);

        clock.Advance(TimeSpan.FromMinutes(480 + 2));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
    }

    [Fact]
    public async Task Not_yet_valid_token_returns_401()
    {
        var clock = new SettableTimeProvider(new DateTimeOffset(2027, 1, 1, 12, 0, 0, TimeSpan.Zero));
        using var factory = WithClock(clock);
        var client = await factory.ClientForAsync("alice@claimant.demo");

        clock.Now = clock.Now.AddMinutes(-5);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me")).StatusCode);
    }

    private WebApplicationFactory<Program> WithClock(TimeProvider clock) =>
        _factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.Replace(ServiceDescriptor.Singleton(clock))));

    private sealed class SettableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

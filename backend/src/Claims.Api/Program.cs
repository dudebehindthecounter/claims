using System.Text;
using Claims.Api.Claims;
using Claims.Api.Documents;
using Claims.Api.Reporting;
using Claims.Api.Handlers;
using Claims.Api.Infrastructure;
using Claims.Api.Infrastructure.Messaging;
using Claims.Api.Infrastructure.OpenApi;
using Scalar.AspNetCore;
using Claims.Api.Notifications;
using System.Text.Json.Serialization;
using Claims.Api.Auth;
using Claims.Domain;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Claims.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;

var builder = WebApplication.CreateBuilder(args);
if (builder.Environment.IsEnvironment("ServiceBus"))
{
    // CreateBuilder reads user-secrets only in Development. The ServiceBus environment is also a local run, so read them
    // here too, then re-add environment variables and the command line so they still take precedence.
    builder.Configuration.AddUserSecrets<Program>(optional: true);
    builder.Configuration.AddEnvironmentVariables();
    builder.Configuration.AddCommandLine(args);
}

builder.Services.TryAddSingleton(TimeProvider.System);
var connectionString = builder.Configuration.GetConnectionString("Claims")
                       ?? throw new InvalidOperationException("ConnectionStrings:Claims is not configured.");
builder.Services.AddDbContext<ClaimsDbContext>(o => o.UseSqlite(connectionString));
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.AddProblemDetails();
builder.Services.AddClaimsOpenApi();
builder.Services.AddExceptionHandler<Claims.Api.Errors.DomainExceptionHandler>();
builder.Services.AddHttpContextAccessor();

var jwtOptions = builder.Services.AddOptions<JwtSettings>().Bind(builder.Configuration.GetSection("Jwt"))
    .Validate(s => Encoding.UTF8.GetByteCount(s.SigningKey) >= 32,
        "Jwt:SigningKey is missing or shorter than 32 bytes. It is not in appsettings.json: set it with " +
        "`dotnet user-secrets set Jwt:SigningKey <key> --project backend/src/Claims.Api` or the environment variable Jwt__SigningKey.");
// The build-time OpenAPI export starts the host but issues no tokens, so a clean clone builds without a key.
if (!BuildContext.IsOpenApiGeneration) jwtOptions.ValidateOnStart();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddSingleton<Claims.Api.Infrastructure.Documents.DocumentStorage>();

// Event pipeline: outbox -> transport -> dispatcher -> idempotent handlers.
builder.Services.AddSingleton<IEventHandler, TriageHandler>();
builder.Services.AddSingleton<IEventHandler, NotificationHandler>();
builder.Services.AddSingleton<EventDispatcher>();
switch (builder.Configuration["Messaging:Transport"])
{
    case "InMemory":
        builder.Services.AddSingleton<InMemoryTransport>();
        builder.Services.AddSingleton<IMessageTransport>(sp => sp.GetRequiredService<InMemoryTransport>());
        if (!BuildContext.IsOpenApiGeneration) builder.Services.AddHostedService(sp => sp.GetRequiredService<InMemoryTransport>());
        break;
    case "ServiceBus":
        builder.Services.AddOptions<ServiceBusOptions>().Bind(builder.Configuration.GetSection("Messaging:ServiceBus"))
            .ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<ServiceBusOptions>, ServiceBusOptionsValidator>();
        builder.Services.AddSingleton(sp => new Azure.Messaging.ServiceBus.ServiceBusClient(sp.GetRequiredService<IOptions<ServiceBusOptions>>().Value.ConnectionString));
        builder.Services.AddSingleton<ServiceBusTransport>();
        builder.Services.AddSingleton<IMessageTransport>(sp => sp.GetRequiredService<ServiceBusTransport>());
        if (!BuildContext.IsOpenApiGeneration) builder.Services.AddHostedService<ServiceBusConsumerService>();
        break;
    default:
        throw new InvalidOperationException(
            $"Messaging:Transport '{builder.Configuration["Messaging:Transport"]}' is not supported (use InMemory or ServiceBus).");
}
builder.Services.AddSingleton<OutboxDispatcherService>();
if (!BuildContext.IsOpenApiGeneration) builder.Services.AddHostedService(sp => sp.GetRequiredService<OutboxDispatcherService>());

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
// Configured via DI so validation uses the same TimeProvider as token issuance.
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtSettings>, TimeProvider>((o, jwt, time) =>
    {
        var s = jwt.Value;
        o.MapInboundClaims = false;
        o.TimeProvider = time;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = s.Issuer,
            ValidAudience = s.Audience,
            IssuerSigningKey = s.Key,
            NameClaimType = "sub",
            RoleClaimType = "role",
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromMinutes(1),
            // Fail closed: both nbf and exp are required. Lifetime is checked against the DI TimeProvider so tests can move the clock.
            LifetimeValidator = (nbf, exp, _, p) =>
            {
                var now = time.GetUtcNow().UtcDateTime;
                return nbf is not null && exp is not null
                       && nbf.Value <= now.Add(p.ClockSkew) && exp.Value >= now.Subtract(p.ClockSkew);
            },
        };
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy("Claimant", p => p.RequireRole(nameof(UserRole.Claimant)))
    .AddPolicy("Officer", p => p.RequireRole(nameof(UserRole.ClaimsOfficer)));


var app = builder.Build();

// Build-time OpenAPI generation only needs the endpoint metadata: no database, seeding or broker.
if (!BuildContext.IsOpenApiGeneration)
{
    await using var scope = app.Services.CreateAsyncScope();
    var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
    var dataSource = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString).DataSource;
    if (Path.GetDirectoryName(dataSource) is { Length: > 0 } dir) Directory.CreateDirectory(dir);
    await db.Database.EnsureCreatedAsync();
    var time = scope.ServiceProvider.GetRequiredService<TimeProvider>();
    await SeedData.SeedAsync(db, app.Configuration.GetValue<bool>("Seed:SampleClaims"), time.GetUtcNow());
    // Recovers triage lost with an in-memory message (see TriageSweep); runs before the transports start.
    await TriageSweep.RunAsync(db, time, app.Logger);
}

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new HealthDto("ok")))
    .WithName("GetHealth").WithTags("Health").Produces<HealthDto>().AllowAnonymous();
// OpenAPI and Scalar are exposed unconditionally for the demo; gate them behind IsDevelopment() in production.
app.MapOpenApi();
app.MapScalarApiReference();
app.MapAuthEndpoints();
app.MapClaimantEndpoints();
app.MapOfficerEndpoints();
app.MapDocumentEndpoints();
app.MapReportingEndpoints();
app.MapNotificationEndpoints();

app.Run();

public record HealthDto(string Status);

public partial class Program;

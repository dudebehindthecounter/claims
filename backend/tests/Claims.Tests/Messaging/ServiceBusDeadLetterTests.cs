using System.Collections.Concurrent;
using System.Net.Http.Json;
using Azure.Messaging.ServiceBus;
using Claims.Api.Claims;
using Claims.Api.Infrastructure.Messaging;
using Claims.Api.Infrastructure.Persistence;
using Claims.Domain;
using Claims.Tests.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.ServiceBus;

namespace Claims.Tests.Messaging;

/// <summary>
/// Runs the real Service Bus emulator (Testcontainers, with the repository's <c>servicebus-emulator/Config.json</c>) and the
/// real API pipeline: outbox -> <see cref="ServiceBusTransport"/> -> topic -> session processor -> dispatcher.
/// Skipped when no Docker engine is available (see <see cref="DockerFactAttribute"/>).
/// </summary>
public sealed class ServiceBusEmulatorFixture : IAsyncLifetime
{
    private ServiceBusContainer? _container;

    public string ConnectionString => _container?.GetConnectionString()
                                      ?? throw new InvalidOperationException("The emulator was not started.");

    public async Task InitializeAsync()
    {
        // Constructing a DockerFact runs the same check xunit uses to decide whether to skip.
        if (new DockerFactAttribute().Skip is not null) return;
        _container = new ServiceBusBuilder("mcr.microsoft.com/azure-messaging/servicebus-emulator:latest")
            .WithAcceptLicenseAgreement(true)
            .WithConfig(Path.Combine(AppContext.BaseDirectory, "servicebus-emulator", "Config.json"))
            .Build();
        await _container.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (_container is not null) await _container.DisposeAsync();
    }
}

public class ServiceBusDeadLetterTests(ServiceBusEmulatorFixture emulator) : IClassFixture<ServiceBusEmulatorFixture>
{
    private const string Topic = "claim-events";
    private const string Subscription = "triage";
    private const int MaxDeliveryCount = 10; // servicebus-emulator/Config.json, triage subscription

    [DockerFact]
    public async Task Message_whose_handler_always_fails_is_dead_lettered_after_max_delivery_count()
    {
        var handler = new AlwaysFailingHandler();
        await using var factory = new ServiceBusFactory(emulator.ConnectionString, handler);
        var alice = await factory.ClientForAsync("alice@claimant.demo");

        var request = new SubmitClaimRequest(ClaimType.Motor, Market.UK, "POL-1001", DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-3)),
            "Rear-ended at lights", 2500m, new MotorDetails("AB12 CDE", false), null);
        var created = (await (await alice.PostAsJsonAsync("/api/claims", request, ClaimsApiFactory.Json))
            .EnsureSuccessStatusCode().Content.ReadFromJsonAsync<ClaimDetailDto>(ClaimsApiFactory.Json))!;
        var claimId = created.Summary.Id;
        Guid eventId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            eventId = (await db.Outbox.AsNoTracking().SingleAsync(o => o.ClaimId == claimId && o.EventType == "ClaimSubmitted")).Id;
        }

        await using var client = new ServiceBusClient(emulator.ConnectionString);
        await using var deadLetters = client.CreateReceiver(Topic, Subscription,
            new ServiceBusReceiverOptions { SubQueue = SubQueue.DeadLetter });
        var dead = await deadLetters.ReceiveMessageAsync(TimeSpan.FromSeconds(60));

        Assert.NotNull(dead);
        Assert.Equal(eventId.ToString(), dead.MessageId);
        Assert.Equal(claimId.ToString(), dead.SessionId);
        Assert.Equal("ClaimSubmitted", dead.Subject);
        Assert.Equal("MaxDeliveryCountExceeded", dead.DeadLetterReason);
        // Every delivery reached the handler and was abandoned; the broker, not the app, gave up.
        Assert.Equal(MaxDeliveryCount, handler.Attempts.GetValueOrDefault(eventId));
        // The claim was never triaged, and the failure did not stop the API.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ClaimsDbContext>();
            Assert.Equal(ClaimPriority.Unassessed, (await db.Claims.AsNoTracking().SingleAsync(c => c.Id == claimId)).Priority);
            Assert.False(await db.ProcessedMessages.AnyAsync(p => p.EventId == eventId));
        }
        await deadLetters.CompleteMessageAsync(dead);
    }

    /// <summary>The in-memory test factory, switched to the Service Bus transport with triage routed to a failing handler.</summary>
    private sealed class ServiceBusFactory(string connectionString, IEventHandler handler) : ClaimsApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.UseSetting("Messaging:Transport", "ServiceBus");
            builder.UseSetting("Messaging:ServiceBus:ConnectionString", connectionString);
            builder.UseSetting("Messaging:ServiceBus:Topic", Topic);
            builder.UseSetting($"Messaging:ServiceBus:Subscriptions:{Subscription}", handler.Name);
            builder.ConfigureTestServices(s => s.AddSingleton(handler));
        }
    }

    private sealed class AlwaysFailingHandler : IEventHandler
    {
        public ConcurrentDictionary<Guid, int> Attempts { get; } = new();
        public string Name => "always-fails";
        public bool CanHandle(string eventType) => eventType == "ClaimSubmitted";

        public Task HandleAsync(EventEnvelope envelope, ClaimsDbContext db, CancellationToken ct)
        {
            Attempts.AddOrUpdate(envelope.EventId, 1, (_, n) => n + 1);
            throw new InvalidOperationException("Simulated handler failure");
        }
    }
}

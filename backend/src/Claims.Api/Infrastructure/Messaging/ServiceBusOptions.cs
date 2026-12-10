namespace Claims.Api.Infrastructure.Messaging;

/// <summary>Bound from <c>Messaging:ServiceBus</c>. A real namespace's connection string comes from an environment variable or user-secrets, never from a committed file.</summary>
public class ServiceBusOptions
{
    public string ConnectionString { get; set; } = "";
    public string Topic { get; set; } = "claim-events";

    /// <summary>Subscription name to the <see cref="IEventHandler.Name"/> it feeds.</summary>
    public Dictionary<string, string> Subscriptions { get; set; } = new();
}

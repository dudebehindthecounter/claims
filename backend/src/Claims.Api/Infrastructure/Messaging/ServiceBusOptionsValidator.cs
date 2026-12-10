using Microsoft.Extensions.Options;

namespace Claims.Api.Infrastructure.Messaging;

/// <summary>Fails startup on a bad Service Bus config: a typo'd handler name would otherwise complete (lose) every message.</summary>
public sealed class ServiceBusOptionsValidator(IEnumerable<IEventHandler> handlers) : IValidateOptions<ServiceBusOptions>
{
    public ValidateOptionsResult Validate(string? name, ServiceBusOptions options)
    {
        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
            failures.Add("Messaging:ServiceBus:ConnectionString is required when Messaging:Transport is ServiceBus (set the env var Messaging__ServiceBus__ConnectionString).");
        if (string.IsNullOrWhiteSpace(options.Topic))
            failures.Add("Messaging:ServiceBus:Topic is required.");
        if (options.Subscriptions.Count == 0)
            failures.Add("Messaging:ServiceBus:Subscriptions must list at least one subscription.");
        var known = handlers.Select(h => h.Name).ToHashSet();
        foreach (var (subscription, handler) in options.Subscriptions.Where(s => !known.Contains(s.Value)))
            failures.Add($"Messaging:ServiceBus:Subscriptions:{subscription} maps to unknown handler '{handler}' (known: {string.Join(", ", known.Order())}).");
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

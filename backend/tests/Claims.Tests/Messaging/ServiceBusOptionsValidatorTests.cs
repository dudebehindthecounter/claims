using Claims.Api.Handlers;
using Claims.Api.Infrastructure.Messaging;

namespace Claims.Tests.Messaging;

public class ServiceBusOptionsValidatorTests
{
    private static ServiceBusOptionsValidator Validator() =>
        new([new TriageHandler(TimeProvider.System), new NotificationHandler(TimeProvider.System)]);

    private static ServiceBusOptions Valid() => new()
    {
        ConnectionString = "Endpoint=sb://x;SharedAccessKeyName=k;SharedAccessKey=v",
        Subscriptions = { ["triage"] = "triage", ["notifications"] = "notifications" },
    };

    [Fact]
    public void Valid_options_pass() => Assert.True(Validator().Validate(null, Valid()).Succeeded);

    [Fact]
    public void Empty_connection_string_fails_with_clear_message()
    {
        var o = Valid();
        o.ConnectionString = "";
        var result = Validator().Validate(null, o);
        Assert.True(result.Failed);
        Assert.Contains("ConnectionString is required", result.FailureMessage);
    }

    [Fact]
    public void Unknown_handler_name_fails()
    {
        var o = Valid();
        o.Subscriptions["notifications"] = "notificatons";
        var result = Validator().Validate(null, o);
        Assert.True(result.Failed);
        Assert.Contains("unknown handler 'notificatons'", result.FailureMessage);
    }
}

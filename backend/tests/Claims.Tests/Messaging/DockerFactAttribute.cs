using DotNet.Testcontainers.Configurations;

namespace Claims.Tests.Messaging;

/// <summary>
/// A fact that needs a Docker engine (Testcontainers). It is skipped when none is found, so <c>dotnet test</c> stays green on
/// a machine without Docker. Set <c>CLAIMS_REQUIRE_DOCKER=1</c> (for example in CI) to run it anyway and fail loudly instead.
/// </summary>
public sealed class DockerFactAttribute : FactAttribute
{
    private static readonly Lazy<bool> Available = new(() =>
    {
        try { return TestcontainersSettings.OS.DockerEndpointAuthConfig is not null; }
        catch { return false; }
    });

    public DockerFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("CLAIMS_REQUIRE_DOCKER") == "1") return;
        if (!Available.Value) Skip = "No Docker engine found (set CLAIMS_REQUIRE_DOCKER=1 to fail instead of skipping).";
    }
}

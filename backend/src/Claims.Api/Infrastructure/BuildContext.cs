using System.Reflection;

namespace Claims.Api.Infrastructure;

/// <summary>Detects the build-time OpenAPI generation run, which must not touch the database, a broker or background loops.</summary>
public static class BuildContext
{
    public static bool IsOpenApiGeneration { get; } =
        Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
}

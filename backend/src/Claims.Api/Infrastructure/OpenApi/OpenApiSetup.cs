using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Claims.Api.Infrastructure.OpenApi;

public static class OpenApiSetup
{
    private const string BearerScheme = "bearer";

    public static IServiceCollection AddClaimsOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info = new OpenApiInfo
                {
                    Title = "Claims Management API",
                    Version = "v1",
                    Description = "Claimant and claims-officer API. Sign in with POST /api/auth/login and send the token as a bearer token.",
                };
                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes[BearerScheme] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = BearerScheme,
                    BearerFormat = "JWT",
                    Description = "JWT issued by POST /api/auth/login.",
                };
                // Enums are serialized as strings (JsonStringEnumConverter); declare the type so generated clients get string unions.
                foreach (var schema in (document.Components.Schemas?.Values ?? []).OfType<OpenApiSchema>())
                    if (schema.Enum is { Count: > 0 } && schema.Type is null) schema.Type = JsonSchemaType.String;
                return Task.CompletedTask;
            });

            // .NET 10 types numbers as number-or-string with a regex pattern (to allow quoted numbers); the API only ever emits plain numbers.
            options.AddSchemaTransformer((schema, context, _) =>
            {
                var type = Nullable.GetUnderlyingType(context.JsonTypeInfo.Type) ?? context.JsonTypeInfo.Type;
                if (!IsNumeric(type) || schema.Type is not { } t) return Task.CompletedTask;
                schema.Type = t & ~JsonSchemaType.String;
                schema.Pattern = null;
                return Task.CompletedTask;
            });

            // Secured operations (authorize metadata, not anonymous) reference the bearer scheme.
            options.AddOperationTransformer((operation, context, _) =>
            {
                var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                if (metadata.OfType<IAllowAnonymous>().Any() || !metadata.OfType<IAuthorizeData>().Any())
                    return Task.CompletedTask;
                operation.Security ??= [];
                operation.Security.Add(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference(BearerScheme, context.Document)] = [],
                });
                return Task.CompletedTask;
            });

            // The download response is a raw file stream.
            options.AddOperationTransformer((operation, context, _) =>
            {
                if (context.Description.ActionDescriptor.EndpointMetadata.OfType<EndpointNameMetadata>()
                        .All(m => m.EndpointName != "DownloadDocument")
                    || operation.Responses?.TryGetValue("200", out var ok) != true || ok is not OpenApiResponse response)
                    return Task.CompletedTask;
                response.Content = new Dictionary<string, OpenApiMediaType>();
                foreach (var contentType in new[] { "application/pdf", "image/jpeg", "image/png" })
                    response.Content[contentType] = new OpenApiMediaType
                    {
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" },
                    };
                return Task.CompletedTask;
            });
        });

    private static bool IsNumeric(Type t) => Type.GetTypeCode(t) is TypeCode.Decimal or TypeCode.Double or TypeCode.Single
        or TypeCode.Int16 or TypeCode.Int32 or TypeCode.Int64 or TypeCode.UInt16 or TypeCode.UInt32 or TypeCode.UInt64
        or TypeCode.Byte or TypeCode.SByte;
}

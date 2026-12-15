using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Banderas.Api.Infrastructure.Http.OpenApi;

/// <summary>
/// Populates the top-level API metadata in the generated OpenAPI document.
/// </summary>
internal sealed class ApiInfoTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        document.Info = new OpenApiInfo
        {
            Title = "Banderas API",
            Version = "v1",
            Description =
                "Azure-native, .NET-first feature flag evaluation service. "
                + "Supports targeting Rules on user Attributes, weighted Splits, and "
                + "deterministic user bucketing. Includes AI-assisted flag health analysis.",
            Contact = new OpenApiContact
            {
                Name = "Banderas",
                Url = new Uri("https://github.com/amodelandme/Banderas"),
            },
        };

        return Task.CompletedTask;
    }
}

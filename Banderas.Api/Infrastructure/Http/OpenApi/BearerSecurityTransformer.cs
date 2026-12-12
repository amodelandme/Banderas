using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Banderas.Api.Infrastructure.Http.OpenApi;

/// <summary>
/// Declares people's JWT as an HTTP bearer security scheme and requires it on every operation whose
/// endpoint lacks <see cref="IAllowAnonymous"/> metadata: the same metadata the authorization middleware
/// and <c>AnonymousEndpointTests</c> go by. So Scalar has somewhere to enter a token, and the evaluate
/// operation (anonymous until SDK Keys, #126) stays without one.
/// </summary>
internal sealed class BearerSecurityTransformer
    : IOpenApiDocumentTransformer,
        IOpenApiOperationTransformer
{
    /// <summary>The scheme's name in the document: the JwtBearer authentication scheme's own.</summary>
    public const string SchemeName = JwtBearerDefaults.AuthenticationScheme;

    public Task TransformAsync(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        document.AddComponent<IOpenApiSecurityScheme>(
            SchemeName,
            new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "A person's JWT from the configured identity provider.",
            }
        );

        return Task.CompletedTask;
    }

    public Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        bool anonymous = context
            .Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>()
            .Any();
        if (anonymous)
        {
            return Task.CompletedTask;
        }

        operation.Security ??= [];
        operation.Security.Add(
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(SchemeName, context.Document)] = [],
            }
        );

        return Task.CompletedTask;
    }
}

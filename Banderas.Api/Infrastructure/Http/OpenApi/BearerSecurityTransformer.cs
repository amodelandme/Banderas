using Banderas.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Banderas.Api.Infrastructure.Http.OpenApi;

/// <summary>
/// Declares the API's two HTTP bearer security schemes, people's JWT (<c>Bearer</c>) and applications' SDK Key
/// (<c>SdkKey</c>), and requires one on every operation whose endpoint lacks <see cref="IAllowAnonymous"/>
/// metadata, the same metadata the authorization middleware and <c>AnonymousEndpointTests</c> go by: the SDK
/// Key on an endpoint that names <see cref="AuthPolicies.SdkKey"/> (evaluate), the JWT on every other. So Scalar
/// has somewhere to enter either.
/// </summary>
internal sealed class BearerSecurityTransformer
    : IOpenApiDocumentTransformer,
        IOpenApiOperationTransformer
{
    /// <summary>The scheme's name in the document: the JwtBearer authentication scheme's own.</summary>
    public const string SchemeName = JwtBearerDefaults.AuthenticationScheme;

    /// <summary>The SDK Key scheme's name in the document: the SdkKey authentication scheme's own.</summary>
    public const string SdkKeySchemeName = SdkKeyAuthentication.SchemeName;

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
        document.AddComponent<IOpenApiSecurityScheme>(
            SdkKeySchemeName,
            new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                Description =
                    "An application's SDK Key for one Environment: bnd_srv_… (Server Key) or bnd_cli_… (Client Key).",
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
        IList<object> metadata = context.Description.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAllowAnonymous>().Any())
        {
            return Task.CompletedTask;
        }

        string scheme = metadata.OfType<IAuthorizeData>().Any(a => a.Policy == AuthPolicies.SdkKey)
            ? SdkKeySchemeName
            : SchemeName;

        operation.Security ??= [];
        operation.Security.Add(
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(scheme, context.Document)] = [],
            }
        );

        return Task.CompletedTask;
    }
}

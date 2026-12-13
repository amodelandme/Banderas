using Banderas.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.OpenApi;

namespace Banderas.Api.Infrastructure.Http.OpenApi;

/// <summary>
/// Declares the responses the pipeline writes before a controller runs, from each endpoint's metadata, so the next
/// endpoint can't forget them (#145):
/// <list type="bullet">
/// <item><b>401</b> on every operation without <see cref="IAllowAnonymous"/>, the rule
/// <see cref="BearerSecurityTransformer"/> uses for the security requirement.</item>
/// <item><b>403</b> on every operation with a named authorization policy: a role policy (a signed-in person without
/// the role) or <see cref="AuthPolicies.SdkKey"/> (a key for another Project or Environment).</item>
/// <item><b>429</b> with <c>Retry-After</c> on every operation the global rate limiter covers: all but those with
/// <c>DisableRateLimiting()</c> (<see cref="RateLimits"/>).</item>
/// </list>
/// Each body is <c>application/problem+json</c> with the <see cref="ProblemDetails"/> schema, the shape
/// <see cref="ProblemResponses"/> writes. A response an action already declares is left as it is.
/// </summary>
internal sealed class ErrorResponsesTransformer : IOpenApiOperationTransformer
{
    public async Task TransformAsync(
        OpenApiOperation operation,
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        IList<object> metadata = context.Description.ActionDescriptor.EndpointMetadata;
        bool anonymous = metadata.OfType<IAllowAnonymous>().Any();
        bool sdkKey = metadata.OfType<IAuthorizeData>().Any(a => a.Policy == AuthPolicies.SdkKey);
        bool namedPolicy = metadata
            .OfType<IAuthorizeData>()
            .Any(a => !string.IsNullOrEmpty(a.Policy) || !string.IsNullOrEmpty(a.Roles));
        bool rateLimited = !metadata.OfType<DisableRateLimitingAttribute>().Any();

        if (anonymous && !rateLimited)
        {
            return;
        }

        IOpenApiSchema problemSchema = await ProblemDetailsSchemaAsync(context, cancellationToken);
        operation.Responses ??= [];

        if (!anonymous)
        {
            operation.Responses.TryAdd(
                "401",
                Problem(
                    problemSchema,
                    sdkKey
                        ? "No SDK Key, or an unknown or revoked one. A person's JWT is not accepted here."
                        : "No valid JWT: missing, expired, or not from the configured identity provider."
                )
            );
        }

        if (!anonymous && namedPolicy)
        {
            operation.Responses.TryAdd(
                "403",
                Problem(
                    problemSchema,
                    sdkKey
                        ? "This SDK Key is for another Project or Environment."
                        : "Your role doesn't allow this action."
                )
            );
        }

        if (rateLimited)
        {
            OpenApiResponse tooMany = Problem(
                problemSchema,
                "Too many requests. Retry after the number of seconds in the Retry-After header."
            );
            tooMany.Headers = new Dictionary<string, IOpenApiHeader>
            {
                ["Retry-After"] = new OpenApiHeader
                {
                    Description = "Seconds to wait before retrying, rounded up.",
                    Required = true,
                    Schema = new OpenApiSchema { Type = JsonSchemaType.Integer },
                },
            };
            operation.Responses.TryAdd("429", tooMany);
        }
    }

    /// <summary>
    /// A reference to the <see cref="ProblemDetails"/> component, created through the generator so it is the same
    /// schema the actions' own 404 and 409 responses reference.
    /// </summary>
    private static async Task<IOpenApiSchema> ProblemDetailsSchemaAsync(
        OpenApiOperationTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        const string Id = nameof(ProblemDetails);
        OpenApiDocument document = context.Document!;
        if (document.Components?.Schemas?.ContainsKey(Id) != true)
        {
            OpenApiSchema schema = await context.GetOrCreateSchemaAsync(
                typeof(ProblemDetails),
                cancellationToken: cancellationToken
            );
            document.AddComponent<IOpenApiSchema>(Id, schema);
        }

        return new OpenApiSchemaReference(Id, document);
    }

    private static OpenApiResponse Problem(IOpenApiSchema schema, string description) =>
        new()
        {
            Description = description,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                [ProblemResponses.ContentType] = new OpenApiMediaType { Schema = schema },
            },
        };
}

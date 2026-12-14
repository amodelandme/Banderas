using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Banderas.Api.Features.RemoteEvaluation;

/// <summary>
/// Documents the evaluate request's <c>attributes</c>. The DTO carries each value as a raw <c>JsonElement</c>
/// (the validator checks its type), which would otherwise appear as an object of anything. This publishes the
/// count limit and the value types from the validator's own constants.
/// </summary>
internal sealed class AttributesSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        if (
            context.JsonTypeInfo.Type == typeof(EvaluateFlagRequest)
            && schema.Properties?.TryGetValue("attributes", out IOpenApiSchema? attributes) == true
            && attributes is OpenApiSchema owner
        )
        {
            owner.MaxProperties = EvaluateFlagRequestValidator.MaxAttributes;
            owner.AdditionalProperties = new OpenApiSchema
            {
                Type = JsonSchemaType.String | JsonSchemaType.Number | JsonSchemaType.Boolean,
                MaxLength = EvaluateFlagRequestValidator.MaxAttributeStringLength,
            };
        }

        return Task.CompletedTask;
    }
}

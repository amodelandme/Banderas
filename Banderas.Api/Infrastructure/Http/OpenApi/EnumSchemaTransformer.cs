using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Banderas.Api.Infrastructure.Http.OpenApi;

/// <summary>
/// Rewrites enum schemas to use string member names instead of integer values.
/// Fixes the default behavior where enums render as integers in the OpenAPI spec.
/// </summary>
internal sealed class EnumSchemaTransformer : IOpenApiSchemaTransformer
{
    public Task TransformAsync(
        OpenApiSchema schema,
        OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken
    )
    {
        // A nullable enum property (EvaluationErrorCode?) gets its own schema, keyed by the enum's name.
        Type type = context.JsonTypeInfo.Type;
        type = Nullable.GetUnderlyingType(type) ?? type;

        if (!type.IsEnum)
        {
            return Task.CompletedTask;
        }

        schema.Type = JsonSchemaType.String;
        schema.Format = null;
        schema.Enum = Enum.GetNames(type).Select(name => (JsonNode)JsonValue.Create(name)).ToList();

        return Task.CompletedTask;
    }
}

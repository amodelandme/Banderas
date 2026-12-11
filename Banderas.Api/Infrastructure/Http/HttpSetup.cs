using System.Text.Json.Serialization;
using Banderas.Api.Infrastructure.Http.OpenApi;

namespace Banderas.Api.Infrastructure.Http;

public static class HttpSetup
{
    /// <summary>
    /// Registers the controllers, their JSON options and the OpenAPI document with its shared transformers.
    /// A feature registers the transformers of its own schemas.
    /// </summary>
    public static IServiceCollection AddHttp(this IServiceCollection services)
    {
        services
            .AddControllers()
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());

                // A body the parser rejects gives a generic message under the field's path ("$.salt"). The
                // parser's own message names internal .NET types (input security model §6).
                options.AllowInputFormatterExceptionMessages = false;
            });

        services.AddOpenApi(options =>
        {
            options.AddSchemaTransformer<EnumSchemaTransformer>();
            options.AddDocumentTransformer<ApiInfoTransformer>();
        });

        return services;
    }
}

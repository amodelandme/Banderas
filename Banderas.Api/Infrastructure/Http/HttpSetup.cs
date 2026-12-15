using System.Text.Json.Serialization;
using Banderas.Api.Infrastructure.Http.OpenApi;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Banderas.Api.Infrastructure.Http;

public static class HttpSetup
{
    /// <summary>
    /// Registers the controllers, their JSON options, the CORS policies, Forwarded Headers, the rate limits, the OpenAPI document with its shared transformers, and
    /// the exception handlers for domain errors. A feature registers the transformers of its own schemas and
    /// the handlers of its own exceptions.
    /// </summary>
    public static IServiceCollection AddHttp(this IServiceCollection services)
    {
        // In this order: the middleware asks handlers in registration order, and a validation exception with
        // field errors is also a BanderasException. These run before every feature's handlers.
        services.AddExceptionHandler<ValidationExceptionHandler>();
        services.AddExceptionHandler<BanderasExceptionHandler>();

        services
            .AddControllers()
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());

                // A body the parser rejects gives a generic message under the field's path ("$.salt"). The
                // parser's own message names internal .NET types (input security model §6).
                options.AllowInputFormatterExceptionMessages = false;
            })
            // The parser's automatic 400 gets the same members as every other validation 400 (KI-013), and no
            // traceId.
            .ConfigureApiBehaviorOptions(options =>
                options.InvalidModelStateResponseFactory = context =>
                    ProblemResponses.ToResult(
                        ProblemResponses.Validation(context.HttpContext, context.ModelState)
                    )
            );

        // MVC's own client errors (the 415 for a body that isn't JSON) in the house shape (KI-011).
        services.Replace(
            ServiceDescriptor.Singleton<IClientErrorFactory, ProblemClientErrorFactory>()
        );

        services.AddCorsPolicies();
        services.AddTrustedForwardedHeaders();
        services.AddRateLimits();

        services.AddOpenApi(options =>
        {
            options.AddSchemaTransformer<EnumSchemaTransformer>();
            options.AddDocumentTransformer<ApiInfoTransformer>();
            options.AddDocumentTransformer<BearerSecurityTransformer>();
            options.AddOperationTransformer<BearerSecurityTransformer>();
            options.AddOperationTransformer<ErrorResponsesTransformer>();
        });

        return services;
    }
}

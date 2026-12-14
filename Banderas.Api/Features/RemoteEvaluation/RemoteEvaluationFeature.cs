using FluentValidation;
using Microsoft.AspNetCore.OpenApi;

namespace Banderas.Api.Features.RemoteEvaluation;

public static class RemoteEvaluationFeature
{
    /// <summary>
    /// Registers the Remote Evaluation feature: its validator, <see cref="FlagEvaluationService"/> and
    /// telemetry, and the <see cref="AttributesSchemaTransformer"/> of every OpenAPI document. The
    /// <c>Testing</c> environment gets <see cref="NullTelemetryService"/>.
    /// </summary>
    public static IServiceCollection AddRemoteEvaluationFeature(
        this IServiceCollection services,
        IHostEnvironment environment
    )
    {
        services.AddScoped<IValidator<EvaluateFlagRequest>, EvaluateFlagRequestValidator>();

        // Scoped, because it depends on Scoped repositories
        services.AddScoped<FlagEvaluationService>();

        if (environment.IsEnvironment("Testing"))
        {
            services.AddSingleton<ITelemetryService, NullTelemetryService>();
        }
        else
        {
            services.AddSingleton<ITelemetryService, ApplicationInsightsTelemetryService>();
        }

        services.ConfigureAll<OpenApiOptions>(options =>
            options.AddSchemaTransformer<AttributesSchemaTransformer>()
        );

        return services;
    }
}

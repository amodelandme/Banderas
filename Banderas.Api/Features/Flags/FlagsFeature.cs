using FluentValidation;
using Microsoft.AspNetCore.OpenApi;

namespace Banderas.Api.Features.Flags;

public static class FlagsFeature
{
    /// <summary>
    /// Registers the Flags feature: its validators, <see cref="FlagService"/>, <see cref="FlagConfigService"/>
    /// and the <see cref="RolloutSchemaTransformer"/> of every OpenAPI document.
    /// </summary>
    public static IServiceCollection AddFlagsFeature(this IServiceCollection services)
    {
        services.AddScoped<
            IValidator<CreateFlagDefinitionRequest>,
            CreateFlagDefinitionRequestValidator
        >();
        services.AddScoped<
            IValidator<UpdateFlagDefinitionRequest>,
            UpdateFlagDefinitionRequestValidator
        >();
        services.AddScoped<
            IValidator<UpdateEnvironmentConfigRequest>,
            UpdateEnvironmentConfigRequestValidator
        >();

        // Scoped, because they depend on Scoped repositories
        services.AddScoped<FlagService>();
        services.AddScoped<FlagConfigService>();

        services.ConfigureAll<OpenApiOptions>(options =>
            options.AddDocumentTransformer<RolloutSchemaTransformer>()
        );

        return services;
    }
}

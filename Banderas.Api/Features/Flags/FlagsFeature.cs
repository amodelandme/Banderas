using FluentValidation;

namespace Banderas.Api.Features.Flags;

public static class FlagsFeature
{
    /// <summary>
    /// Registers the Flags feature: its validators, <see cref="FlagService"/> and <see cref="FlagConfigService"/>.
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

        return services;
    }
}

using FluentValidation;

namespace Banderas.Api.Features.SdkKeys;

public static class SdkKeysFeature
{
    /// <summary>
    /// Registers the SDK Keys feature: its validator and <see cref="SdkKeyService"/>. The SdkKey authentication
    /// scheme that checks the keys is <c>AddSdkKeyAuthentication()</c>'s, in <c>Infrastructure/Auth</c>.
    /// </summary>
    public static IServiceCollection AddSdkKeysFeature(this IServiceCollection services)
    {
        services.AddScoped<IValidator<CreateSdkKeyRequest>, CreateSdkKeyRequestValidator>();

        // Scoped, because it depends on Scoped repositories
        services.AddScoped<SdkKeyService>();

        return services;
    }
}

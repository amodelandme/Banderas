using FluentValidation;

namespace Banderas.Api.Features.Audit;

public static class AuditFeature
{
    /// <summary>Registers the Audit feature, the log's read side: its validator and <see cref="AuditService"/>.</summary>
    public static IServiceCollection AddAuditFeature(this IServiceCollection services)
    {
        services.AddScoped<IValidator<AuditQueryRequest>, AuditQueryRequestValidator>();

        // Scoped, because it depends on a Scoped repository
        services.AddScoped<AuditService>();

        return services;
    }
}

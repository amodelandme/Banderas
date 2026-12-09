using FluentValidation;

namespace Banderas.Api.Features.Projects;

public static class ProjectsFeature
{
    /// <summary>Registers the Projects feature: its validators and <see cref="ProjectService"/>.</summary>
    public static IServiceCollection AddProjectsFeature(this IServiceCollection services)
    {
        services.AddScoped<IValidator<CreateProjectRequest>, CreateProjectRequestValidator>();
        services.AddScoped<
            IValidator<CreateEnvironmentRequest>,
            CreateEnvironmentRequestValidator
        >();

        // Scoped, because it depends on Scoped repositories
        services.AddScoped<ProjectService>();

        return services;
    }
}

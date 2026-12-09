using Banderas.Application.AI;
using Banderas.Application.Interfaces;
using Banderas.Application.Services;
using Banderas.Application.Validators;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Banderas.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Validators — registered explicitly; IValidator<T> injected into controllers
        services.AddScoped<IValidator<DTOs.CreateProjectRequest>, CreateProjectRequestValidator>();
        services.AddScoped<
            IValidator<DTOs.CreateEnvironmentRequest>,
            CreateEnvironmentRequestValidator
        >();
        services.AddScoped<
            IValidator<DTOs.CreateFlagDefinitionRequest>,
            CreateFlagDefinitionRequestValidator
        >();
        services.AddScoped<
            IValidator<DTOs.UpdateFlagDefinitionRequest>,
            UpdateFlagDefinitionRequestValidator
        >();
        services.AddScoped<
            IValidator<DTOs.UpdateEnvironmentConfigRequest>,
            UpdateEnvironmentConfigRequestValidator
        >();
        services.AddScoped<IValidator<DTOs.EvaluateFlagRequest>, EvaluateFlagRequestValidator>();
        services.AddScoped<
            IValidator<DTOs.ProjectHealthAnalysisRequest>,
            ProjectHealthAnalysisRequestValidator
        >();

        // AI — Prompt sanitizer lives in Application (pure string logic, no I/O)
        services.AddScoped<IPromptSanitizer, PromptSanitizer>();

        // Services: Scoped, because they depend on Scoped repositories
        services.AddScoped<IFlagManagementService, FlagManagementService>();
        services.AddScoped<IFlagEvaluationService, FlagEvaluationService>();
        services.AddScoped<IFlagHealthService, FlagHealthService>();

        return services;
    }
}

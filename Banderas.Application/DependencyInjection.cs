using Banderas.Application.AI;
using Banderas.Application.Evaluation;
using Banderas.Application.Interfaces;
using Banderas.Application.Services;
using Banderas.Application.Strategies;
using Banderas.Application.Validators;
using Banderas.Domain.Interfaces;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Banderas.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        // Validators — registered explicitly; IValidator<T> injected into controllers
        services.AddScoped<IValidator<DTOs.CreateFlagRequest>, CreateFlagRequestValidator>();
        services.AddScoped<IValidator<DTOs.UpdateFlagRequest>, UpdateFlagRequestValidator>();
        services.AddScoped<IValidator<DTOs.EvaluationRequest>, EvaluationRequestValidator>();
        services.AddScoped<IValidator<DTOs.FlagHealthRequest>, FlagHealthRequestValidator>();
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

        // Strategy config validators — Singleton: stateless, pure validation
        // Adding a new strategy? Implement IRolloutStrategy + IStrategyConfigValidator, register both here.
        services.AddSingleton<IStrategyConfigValidator, NoneConfigValidator>();
        services.AddSingleton<IStrategyConfigValidator, PercentageConfigValidator>();
        services.AddSingleton<IStrategyConfigValidator, RoleBasedConfigValidator>();
        services.AddSingleton<StrategyConfigFactory>();

        // Strategies — Singleton: stateless, safe to share across requests
        services.AddSingleton<IRolloutStrategy, NoneStrategy>();
        services.AddSingleton<IRolloutStrategy, PercentageStrategy>();
        services.AddSingleton<IRolloutStrategy, RoleStrategy>();

        // Evaluator — Singleton: depends only on Singleton strategies
        services.AddSingleton<FeatureEvaluator>();

        // Service — Scoped: depends on Scoped repository
        services.AddScoped<IBanderasService, BanderasService>();
        services.AddScoped<IFlagManagementService, FlagManagementService>();
        services.AddScoped<IFlagEvaluationService, FlagEvaluationService>();
        services.AddScoped<IFlagHealthService, FlagHealthService>();

        return services;
    }
}

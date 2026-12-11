using Azure.Identity;
using FluentValidation;
using Microsoft.SemanticKernel;

namespace Banderas.Api.Features.HealthAnalysis;

public static class HealthAnalysisFeature
{
    /// <summary>
    /// Registers the Health Analysis feature: its validator, <see cref="IPromptSanitizer"/>,
    /// <see cref="FlagHealthService"/>, the <see cref="IAiFlagAnalyzer"/> and the 503 for
    /// <see cref="AiAnalysisUnavailableException"/>. The <c>Testing</c> environment
    /// skips Semantic Kernel and Azure credentials and registers no analyzer: tests supply their own.
    /// </summary>
    public static IServiceCollection AddHealthAnalysisFeature(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment
    )
    {
        services.AddScoped<
            IValidator<ProjectHealthAnalysisRequest>,
            ProjectHealthAnalysisRequestValidator
        >();

        // Pure string logic, no I/O
        services.AddScoped<IPromptSanitizer, PromptSanitizer>();

        // Scoped, because it depends on Scoped repositories
        services.AddScoped<FlagHealthService>();

        // GlobalExceptionMiddleware hands it the exceptions it does not map itself
        services.AddExceptionHandler<AiAnalysisUnavailableExceptionHandler>();

        if (environment.IsEnvironment("Testing"))
        {
            return services;
        }

        string? endpoint = configuration["AzureOpenAI:Endpoint"];

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            services.AddScoped<IAiFlagAnalyzer>(_ => new UnavailableAiFlagAnalyzer(
                "Azure OpenAI endpoint is not configured."
            ));

            return services;
        }

        string? configuredDeploymentName = configuration["AzureOpenAI:DeploymentName"];
        string deploymentName = string.IsNullOrWhiteSpace(configuredDeploymentName)
            ? "gpt-5-mini"
            : configuredDeploymentName;

        IKernelBuilder kernelBuilder = Kernel.CreateBuilder();
        kernelBuilder.AddAzureOpenAIChatCompletion(
            deploymentName,
            endpoint,
            new DefaultAzureCredential()
        );

        services.AddSingleton(kernelBuilder.Build());
        services.AddScoped<IAiFlagAnalyzer, AiFlagAnalyzer>();

        return services;
    }
}

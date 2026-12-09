using Banderas.Application.AI;
using Banderas.Application.DTOs;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Domain.Interfaces;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Application.Services;

/// <summary>
/// The AI health analysis for one Project. Analytical only: it never changes a Flag (ADR-0009).
/// Speaks only DTOs: no domain type crosses this boundary.
/// </summary>
public sealed class FlagHealthService
{
    private readonly IProjectRepository _projects;
    private readonly IFlagDefinitionRepository _flags;
    private readonly IAiFlagAnalyzer _analyzer;
    private readonly IPromptSanitizer _promptSanitizer;

    public FlagHealthService(
        IProjectRepository projects,
        IFlagDefinitionRepository flags,
        IAiFlagAnalyzer analyzer,
        IPromptSanitizer promptSanitizer
    )
    {
        _projects = projects;
        _flags = flags;
        _analyzer = analyzer;
        _promptSanitizer = promptSanitizer;
    }

    /// <summary>
    /// Analyses the Project's non-archived Flags, each with its config in every Environment. Every
    /// operator-written field goes through the prompt sanitizer before it reaches the model (see
    /// <see cref="FlagHealthInputBuilder"/>). The request has passed its validator.
    /// </summary>
    /// <returns>One assessment per Flag, identified by Flag Key. A Project with no Flags gets none.</returns>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="Exceptions.AiAnalysisUnavailableException">The AI analysis is unavailable.</exception>
    public async Task<ProjectHealthAnalysisResponse> AnalyzeAsync(
        string projectKey,
        ProjectHealthAnalysisRequest request,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        int threshold =
            request.StalenessThresholdDays ?? FlagHealthConstants.DefaultStalenessThresholdDays;

        Project project = await _projects.GetRequiredAsync(projectKey, ct);
        IReadOnlyList<Environment> environments = await _projects.GetEnvironmentsAsync(
            project.Id,
            ct
        );
        IReadOnlyList<FlagDefinition> flags = await _flags.GetAllAsync(project.Id, ct);

        // Nothing to assess, so don't call the AI: it must return an assessment for every Flag, and it
        // rejects an empty list.
        if (flags.Count == 0)
        {
            return new ProjectHealthAnalysisResponse
            {
                Summary = $"Project '{project.Key}' has no Flags to analyse.",
                Flags = [],
                AnalyzedAt = DateTimeOffset.UtcNow,
                StalenessThresholdDays = threshold,
            };
        }

        IReadOnlyList<FlagHealthInput> inputs = FlagHealthInputBuilder.Build(
            environments,
            flags,
            _promptSanitizer
        );

        ProjectHealthAnalysisResponse analysis = await _analyzer.AnalyzeProjectAsync(
            inputs,
            threshold,
            ct
        );

        // The model saw sanitized Keys, and the sanitizer can change a valid Key ("disregard-cache"). Give
        // the caller back the Keys it stored. Keys match the Key pattern, so no two sanitize alike.
        Dictionary<string, string> storedKeys = flags.ToDictionary(
            flag => _promptSanitizer.Sanitize(flag.Key),
            flag => flag.Key,
            StringComparer.Ordinal
        );
        return analysis with
        {
            Flags =
            [
                .. analysis.Flags.Select(a =>
                    a with
                    {
                        Key = storedKeys.GetValueOrDefault(a.Key, a.Key),
                    }
                ),
            ],
        };
    }
}

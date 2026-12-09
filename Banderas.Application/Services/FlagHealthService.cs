using Banderas.Application.AI;
using Banderas.Application.DTOs;
using Banderas.Application.Interfaces;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Domain.Interfaces;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Application.Services;

/// <inheritdoc cref="IFlagHealthService"/>
public sealed class FlagHealthService : IFlagHealthService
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

    public async Task<ProjectHealthAnalysisResponse> AnalyzeAsync(
        string projectKey,
        FlagHealthRequest request,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        int threshold =
            request.StalenessThresholdDays ?? FlagHealthConstants.DefaultStalenessThresholdDays;

        Project project =
            await _projects.GetByKeyAsync(projectKey, ct)
            ?? throw new ProjectNotFoundException(projectKey);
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

        List<FlagHealthInput> inputs =
        [
            .. flags.Select(flag => ToSanitizedInput(flag, environments)),
        ];

        return await _analyzer.AnalyzeProjectAsync(inputs, threshold, ct);
    }

    /// <summary>
    /// Every operator-written string goes through the prompt sanitizer: Key, Name, description, tags,
    /// Variation keys and values, Environment keys, Off Variations and rollout JSON. Rollout JSON gets prompt
    /// sanitization only, never <c>InputSanitizer</c>. The Variation kind is enum-derived, not operator input.
    /// </summary>
    private FlagHealthInput ToSanitizedInput(
        FlagDefinition flag,
        IReadOnlyList<Environment> environments
    ) =>
        new(
            _promptSanitizer.Sanitize(flag.Key),
            _promptSanitizer.Sanitize(flag.Name),
            flag.Description is null ? null : _promptSanitizer.Sanitize(flag.Description),
            [.. flag.Tags.Select(_promptSanitizer.Sanitize)],
            [
                .. flag.Variations.Select(v => new VariationResponse(
                    _promptSanitizer.Sanitize(v.Key),
                    v.Kind.ToString(),
                    _promptSanitizer.Sanitize(v.Value)
                )),
            ],
            flag.CreatedAt,
            flag.UpdatedAt,
            [
                .. environments.Join(
                    flag.Configs,
                    environment => environment.Id,
                    config => config.EnvironmentId,
                    (environment, config) =>
                        new EnvironmentConfigHealthInput(
                            _promptSanitizer.Sanitize(environment.Key),
                            config.IsOn,
                            _promptSanitizer.Sanitize(config.OffVariation),
                            _promptSanitizer.Sanitize(config.Rollout)
                        )
                ),
            ]
        );
}

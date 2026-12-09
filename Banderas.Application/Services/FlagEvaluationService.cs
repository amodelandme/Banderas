using System.Text.Json;
using Banderas.Application.DTOs;
using Banderas.Application.Interfaces;
using Banderas.Application.Telemetry;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Domain.Interfaces;
using Banderas.Evaluation;
using Microsoft.Extensions.Logging;
using DomainVariationKind = Banderas.Domain.Enums.VariationKind;
using EngineVariationKind = Banderas.Evaluation.VariationKind;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Application.Services;

/// <inheritdoc cref="IFlagEvaluationService"/>
public sealed class FlagEvaluationService : IFlagEvaluationService
{
    private readonly IProjectRepository _projects;
    private readonly IFlagDefinitionRepository _flags;
    private readonly ITelemetryService _telemetry;
    private readonly ILogger<FlagEvaluationService> _logger;

    public FlagEvaluationService(
        IProjectRepository projects,
        IFlagDefinitionRepository flags,
        ITelemetryService telemetry,
        ILogger<FlagEvaluationService> logger
    )
    {
        _projects = projects;
        _flags = flags;
        _telemetry = telemetry;
        _logger = logger;
    }

    public async Task<FlagEvaluationResponse> EvaluateAsync(
        string projectKey,
        string environmentKey,
        string flagKey,
        EvaluationContext context,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(context);

        Project project =
            await _projects.GetByKeyAsync(projectKey, ct)
            ?? throw new ProjectNotFoundException(projectKey);
        IReadOnlyList<Environment> environments = await _projects.GetEnvironmentsAsync(
            project.Id,
            ct
        );
        Environment environment =
            environments.FirstOrDefault(e => e.Key == environmentKey)
            ?? throw new EnvironmentNotFoundException(project.Key, environmentKey);

        // The Ruleset holds only the Flag asked for: that is all the engine reads. Archived Flags are never
        // loaded, so an archived Key gives FlagNotFound, as an unknown one does.
        FlagDefinition? flag = await _flags.GetByKeyAsync(project.Id, flagKey, ct);
        Ruleset ruleset = new(flag is null ? [] : [ToRulesetFlag(flag, environment)]);

        // The context is passed unchanged: the validator rejected anything cleaning would change.
        EvaluationDetail detail = Evaluator.Evaluate(ruleset, flagKey, context);

        Record(project.Key, environment.Key, detail, context);
        return ToResponse(detail);
    }

    private static RulesetFlag ToRulesetFlag(FlagDefinition flag, Environment environment)
    {
        List<RulesetVariation> variations =
        [
            .. flag.Variations.Select(v => new RulesetVariation(v.Key, ToEngine(v.Kind), v.Value)),
        ];

        // Eager configs: a live Flag has one in every Environment of its Project. If one is missing anyway,
        // fail closed: an on Flag with no rollout, which the engine answers with Reason Error / ParseError.
        EnvironmentConfig? config = flag.Configs.SingleOrDefault(c =>
            c.EnvironmentId == environment.Id
        );
        return config is null
            ? new RulesetFlag(flag.Key, variations, flag.Salt, true, variations[0].Key, null)
            : new RulesetFlag(
                flag.Key,
                variations,
                flag.Salt,
                config.IsOn,
                config.OffVariation,
                config.Rollout
            );
    }

    private static EngineVariationKind ToEngine(DomainVariationKind kind) =>
        kind switch
        {
            DomainVariationKind.Boolean => EngineVariationKind.Boolean,
            DomainVariationKind.String => EngineVariationKind.String,
            DomainVariationKind.Number => EngineVariationKind.Number,
            DomainVariationKind.Json => EngineVariationKind.Json,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };

    private static FlagEvaluationResponse ToResponse(EvaluationDetail detail) =>
        new(
            detail.FlagKey,
            detail.VariationKey,
            detail.Value is null ? null : JsonElement.Parse(detail.Value),
            detail.Reason,
            detail.ErrorCode,
            detail.ErrorMessage
        );

    private void Record(
        string projectKey,
        string environmentKey,
        EvaluationDetail detail,
        EvaluationContext context
    )
    {
        _telemetry.TrackFlagEvaluation(
            projectKey,
            environmentKey,
            detail.FlagKey,
            detail.Reason,
            detail.VariationKey,
            detail.ErrorCode
        );

        LogLevel level =
            detail.Reason == EvaluationReason.Error ? LogLevel.Warning : LogLevel.Information;
        if (!_logger.IsEnabled(level))
        {
            return;
        }

        // The user ID is logged only as a hash, never raw.
        _logger.Log(
            level,
            "Flag evaluation complete. Project={ProjectKey} Environment={EnvironmentKey} Flag={FlagKey} "
                + "UserId={UserId} Reason={Reason} Variation={VariationKey} ErrorCode={ErrorCode}",
            projectKey,
            environmentKey,
            detail.FlagKey,
            UserIdFingerprint.Of(context.UserId),
            detail.Reason,
            detail.VariationKey,
            detail.ErrorCode
        );
    }
}

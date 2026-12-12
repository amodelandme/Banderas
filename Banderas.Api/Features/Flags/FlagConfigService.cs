using Banderas.Api.Infrastructure.Persistence;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Evaluation;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Api.Features.Flags;

/// <summary>
/// A Flag's config in one Environment: get and replace. Speaks only DTOs: no domain type crosses this
/// boundary.
/// </summary>
public sealed class FlagConfigService
{
    private readonly ProjectRepository _projects;
    private readonly FlagDefinitionRepository _flags;

    public FlagConfigService(ProjectRepository projects, FlagDefinitionRepository flags)
    {
        _projects = projects;
        _flags = flags;
    }

    /// <summary>A Flag's config in one Environment.</summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="EnvironmentNotFoundException">The Project has no Environment with this key.</exception>
    /// <exception cref="FlagNotFoundException">No non-archived Flag has this Key.</exception>
    public async Task<EnvironmentConfigResponse> GetConfigAsync(
        string projectKey,
        string flagKey,
        string environmentKey,
        CancellationToken ct = default
    )
    {
        Project project = await _projects.GetRequiredAsync(projectKey, ct);
        Environment environment = await _projects.GetRequiredEnvironmentAsync(
            project,
            environmentKey,
            ct
        );
        FlagDefinition flag = await _flags.GetRequiredAsync(project, flagKey, ct);

        // Eager configs: a live Flag has one in every Environment of its Project.
        EnvironmentConfig config = flag.Configs.Single(c => c.EnvironmentId == environment.Id);
        return FlagDefinitionMappings.ToResponse(config, environment.Key);
    }

    /// <summary>
    /// Replaces a Flag's config in one Environment: on/off, the Off Variation and the rollout. No other
    /// Environment changes. The request has passed its validator; this checks it against the Flag's menu.
    /// </summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="EnvironmentNotFoundException">The Project has no Environment with this key.</exception>
    /// <exception cref="FlagNotFoundException">No Flag, archived or not, has this Key.</exception>
    /// <exception cref="FlagDomainException">The Flag is archived.</exception>
    /// <exception cref="BanderasValidationException">
    /// The Off Variation or a Variation the rollout serves isn't in the Flag's menu.
    /// </exception>
    /// <exception cref="FlagConcurrencyException">The config changed concurrently.</exception>
    public async Task UpdateConfigAsync(
        string projectKey,
        string flagKey,
        string environmentKey,
        UpdateEnvironmentConfigRequest request,
        Caller caller,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(caller);

        Project project = await _projects.GetRequiredAsync(projectKey, ct);

        // Under the Project lock, because the menu check below reads the definition while writing only the
        // config: a menu edit (#90) committed in between would otherwise leave the config pointing at a
        // removed Variation, and neither row's concurrency token would notice.
        await _projects.InProjectLockAsync(
            project.Id,
            async () =>
            {
                Environment environment = await _projects.GetRequiredEnvironmentAsync(
                    project,
                    environmentKey,
                    ct
                );
                FlagDefinition flag = await _flags.GetRequiredForUpdateAsync(project, flagKey, ct);

                // Before the menu check below: an Archived Flag takes no change, valid or not.
                flag.EnsureNotArchived();

                string offVariation = request.OffVariation!;
                IReadOnlyList<string> menu = [.. flag.Variations.Select(v => v.Key)];
                RolloutParseResult rollout = Rollout.Parse(request.Rollout.GetRawText(), menu);

                Dictionary<string, string[]> errors = [];
                if (!menu.Contains(offVariation, StringComparer.Ordinal))
                {
                    errors[nameof(request.OffVariation)] =
                    [
                        $"The Off Variation '{offVariation}' isn't in the Flag's menu.",
                    ];
                }

                if (rollout.Rollout is null)
                {
                    errors[nameof(request.Rollout)] = [.. rollout.Errors];
                }

                if (errors.Count > 0)
                {
                    throw new BanderasValidationException(errors);
                }

                // Stored in the engine's canonical form: the same document, without any formatting.
                flag.Configure(
                    environment,
                    request.IsOn!.Value,
                    offVariation,
                    rollout.Rollout!.ToJson()
                );
                await _flags.SaveChangesAsync(ct);
                return true;
            },
            ct
        );
    }
}

using Banderas.Api.Infrastructure.Persistence;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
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
    private readonly AuditRepository _audit;

    public FlagConfigService(
        ProjectRepository projects,
        FlagDefinitionRepository flags,
        AuditRepository audit
    )
    {
        _projects = projects;
        _flags = flags;
        _audit = audit;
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

        return FlagDefinitionMappings.ToResponse(flag.GetConfig(environment), environment.Key);
    }

    /// <summary>
    /// Replaces a Flag's config in one Environment: on/off, the Off Variation and the rollout. No other
    /// Environment changes. The request has passed its validator (every field present); the one configure
    /// operation, <see cref="EnvironmentConfigRules.TryConfigure"/>, applies every other rule.
    /// </summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="EnvironmentNotFoundException">The Project has no Environment with this key.</exception>
    /// <exception cref="ForbiddenException">
    /// The Environment is marked as production and <paramref name="caller"/> isn't an Admin.
    /// </exception>
    /// <exception cref="FlagNotFoundException">No Flag, archived or not, has this Key.</exception>
    /// <exception cref="FlagDomainException">The Flag is archived.</exception>
    /// <exception cref="BanderasValidationException">
    /// The rollout is invalid, or the Off Variation or a Variation the rollout serves isn't in the Flag's menu.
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

                // Before the Flag lookup, so a refused caller learns nothing about which Flags exist.
                EnsureMayChangeConfigIn(environment, caller);

                FlagDefinition flag = await _flags.GetRequiredForUpdateAsync(project, flagKey, ct);
                ConfigState before = AuditTrail.ConfigOf(flag.GetConfig(environment));

                // The validator checked only that each field is present.
                IReadOnlyDictionary<string, string[]> errors = EnvironmentConfigRules.TryConfigure(
                    flag,
                    environment,
                    request.IsOn!.Value,
                    request.OffVariation!,
                    request.Rollout
                );
                if (errors.Count > 0)
                {
                    throw new BanderasValidationException(errors);
                }

                // Only once the change succeeded, so a refused change leaves no entry.
                _audit.Add(
                    AuditTrail.ConfigUpdated(
                        caller,
                        project.Key,
                        environment.Key,
                        flag.Key,
                        before,
                        AuditTrail.ConfigOf(flag.GetConfig(environment))
                    )
                );
                await _flags.SaveChangesAsync(ct);
                return true;
            },
            ct
        );
    }

    /// <summary>
    /// The production rule (#122, ADR-0012): only an Admin changes a config in an Environment marked as
    /// production. The route's policy has already required at least Editor; this is the part it can't see,
    /// because only the loaded Environment says whether it is production.
    /// </summary>
    private static void EnsureMayChangeConfigIn(Environment environment, Caller caller)
    {
        if (environment.IsProduction && !caller.IsAtLeast(Role.Admin))
        {
            throw new ForbiddenException(
                $"Only an Admin can change a Flag's config in '{environment.Key}', an Environment marked as production."
            );
        }
    }
}

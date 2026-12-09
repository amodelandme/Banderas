using System.Text.Json;
using Banderas.Application.DTOs;
using Banderas.Application.Interfaces;
using Banderas.Application.Validators;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Domain.Interfaces;
using Banderas.Evaluation;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Application.Services;

/// <inheritdoc cref="IFlagManagementService"/>
public sealed class FlagManagementService : IFlagManagementService
{
    private readonly IProjectRepository _projects;
    private readonly IFlagDefinitionRepository _flags;

    public FlagManagementService(IProjectRepository projects, IFlagDefinitionRepository flags)
    {
        _projects = projects;
        _flags = flags;
    }

    public async Task<ProjectResponse> CreateProjectAsync(
        CreateProjectRequest request,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        Project project = new(Clean(request.Key), Clean(request.Name));

        if (await _projects.ExistsAsync(project.Key, ct))
        {
            throw new DuplicateProjectKeyException(project.Key);
        }

        await _projects.AddAsync(project, ct);
        await _projects.SaveChangesAsync(ct);
        return ToResponse(project);
    }

    public async Task<IReadOnlyList<ProjectResponse>> GetProjectsAsync(
        CancellationToken ct = default
    )
    {
        IReadOnlyList<Project> projects = await _projects.GetAllAsync(ct);
        return [.. projects.Select(ToResponse)];
    }

    public async Task<ProjectResponse> GetProjectAsync(
        string projectKey,
        CancellationToken ct = default
    ) => ToResponse(await RequireProjectAsync(projectKey, ct));

    public async Task<EnvironmentResponse> CreateEnvironmentAsync(
        string projectKey,
        CreateEnvironmentRequest request,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        Project project = await RequireProjectAsync(projectKey, ct);
        Environment environment = new(
            project,
            Clean(request.Key),
            Clean(request.Name),
            request.IsProduction
        );

        // Under the Project lock, so a Flag created at the same time is either already committed (and
        // listed below) or waits and then sees this Environment.
        return await _projects.InProjectLockAsync(
            project.Id,
            async () =>
            {
                if (await _projects.EnvironmentExistsAsync(project.Id, environment.Key, ct))
                {
                    throw new DuplicateEnvironmentKeyException(project.Key, environment.Key);
                }

                await _projects.AddEnvironmentAsync(environment, ct);

                // Eager configs: every live Flag gets an off config here. Both repositories share one
                // unit of work, so the Environment and its configs are saved together.
                foreach (FlagDefinition flag in await _flags.GetAllForUpdateAsync(project.Id, ct))
                {
                    flag.AddDefaultConfig(environment);
                }

                await _projects.SaveChangesAsync(ct);
                return ToResponse(environment);
            },
            ct
        );
    }

    public async Task<IReadOnlyList<EnvironmentResponse>> GetEnvironmentsAsync(
        string projectKey,
        CancellationToken ct = default
    )
    {
        Project project = await RequireProjectAsync(projectKey, ct);
        IReadOnlyList<Environment> environments = await _projects.GetEnvironmentsAsync(
            project.Id,
            ct
        );
        return [.. environments.Select(ToResponse)];
    }

    public async Task<FlagDefinitionResponse> CreateFlagAsync(
        string projectKey,
        CreateFlagDefinitionRequest request,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        Project project = await RequireProjectAsync(projectKey, ct);
        string key = Clean(request.Key);

        // Under the Project lock, so an Environment created at the same time is either already
        // committed (and read below) or waits and then sees this Flag.
        return await _projects.InProjectLockAsync(
            project.Id,
            async () =>
            {
                if (await _flags.KeyExistsAsync(project.Id, key, ct))
                {
                    throw new DuplicateFlagKeyException(project.Key, key);
                }

                IReadOnlyList<Environment> environments = await _projects.GetEnvironmentsAsync(
                    project.Id,
                    ct
                );
                FlagDefinition flag = new(
                    project,
                    key,
                    Clean(request.Name),
                    [.. request.Variations.Select(v => v.ToDomain())],
                    environments,
                    CleanDescription(request.Description),
                    NormalizeTags(request.Tags)
                );

                await _flags.AddAsync(flag, ct);
                await _flags.SaveChangesAsync(ct);
                return ToResponse(flag, environments);
            },
            ct
        );
    }

    public async Task<IReadOnlyList<FlagDefinitionResponse>> GetFlagsAsync(
        string projectKey,
        CancellationToken ct = default
    )
    {
        Project project = await RequireProjectAsync(projectKey, ct);
        IReadOnlyList<Environment> environments = await _projects.GetEnvironmentsAsync(
            project.Id,
            ct
        );
        IReadOnlyList<FlagDefinition> flags = await _flags.GetAllAsync(project.Id, ct);
        return [.. flags.Select(flag => ToResponse(flag, environments))];
    }

    public async Task<FlagDefinitionResponse> GetFlagAsync(
        string projectKey,
        string flagKey,
        CancellationToken ct = default
    )
    {
        Project project = await RequireProjectAsync(projectKey, ct);
        FlagDefinition flag =
            await _flags.GetByKeyAsync(project.Id, flagKey, ct)
            ?? throw new FlagNotFoundException(project.Key, flagKey);
        IReadOnlyList<Environment> environments = await _projects.GetEnvironmentsAsync(
            project.Id,
            ct
        );
        return ToResponse(flag, environments);
    }

    public async Task UpdateFlagAsync(
        string projectKey,
        string flagKey,
        UpdateFlagDefinitionRequest request,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        Project project = await RequireProjectAsync(projectKey, ct);

        // Under the Project lock, because the Variation-in-use check reads the configs while writing only the
        // definition: a config update committed in between could otherwise start using a removed Variation.
        await _projects.InProjectLockAsync(
            project.Id,
            async () =>
            {
                FlagDefinition flag =
                    await _flags.GetByKeyForUpdateAsync(project.Id, flagKey, ct)
                    ?? throw await MissingFlagAsync(project, flagKey, ct);
                IReadOnlyList<Environment> environments = await _projects.GetEnvironmentsAsync(
                    project.Id,
                    ct
                );

                // Null means no change for description, tags and Variations.
                flag.UpdateDefinition(
                    Clean(request.Name),
                    request.Description is null
                        ? flag.Description
                        : CleanDescription(request.Description),
                    request.Tags is null ? flag.Tags : NormalizeTags(request.Tags),
                    request.Variations is null
                        ? flag.Variations
                        : [.. request.Variations.Select(v => v.ToDomain())],
                    environments
                );
                await _flags.SaveChangesAsync(ct);
                return true;
            },
            ct
        );
    }

    public async Task ArchiveFlagAsync(
        string projectKey,
        string flagKey,
        CancellationToken ct = default
    )
    {
        Project project = await RequireProjectAsync(projectKey, ct);

        // Under the Project lock, so an Environment created at the same time never adds a config to a
        // Flag that is being archived.
        await _projects.InProjectLockAsync(
            project.Id,
            async () =>
            {
                FlagDefinition flag =
                    await _flags.GetByKeyForUpdateAsync(project.Id, flagKey, ct)
                    ?? throw new FlagNotFoundException(project.Key, flagKey);

                flag.Archive();
                await _flags.SaveChangesAsync(ct);
                return true;
            },
            ct
        );
    }

    public async Task<EnvironmentConfigResponse> GetConfigAsync(
        string projectKey,
        string flagKey,
        string environmentKey,
        CancellationToken ct = default
    )
    {
        Project project = await RequireProjectAsync(projectKey, ct);
        Environment environment = await RequireEnvironmentAsync(project, environmentKey, ct);
        FlagDefinition flag =
            await _flags.GetByKeyAsync(project.Id, flagKey, ct)
            ?? throw new FlagNotFoundException(project.Key, flagKey);

        // Eager configs: a live Flag has one in every Environment of its Project.
        EnvironmentConfig config = flag.Configs.Single(c => c.EnvironmentId == environment.Id);
        return ToResponse(config, environment.Key);
    }

    public async Task UpdateConfigAsync(
        string projectKey,
        string flagKey,
        string environmentKey,
        UpdateEnvironmentConfigRequest request,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        Project project = await RequireProjectAsync(projectKey, ct);

        // Under the Project lock, because the menu check below reads the definition while writing only the
        // config: a menu edit (#90) committed in between would otherwise leave the config pointing at a
        // removed Variation, and neither row's concurrency token would notice.
        await _projects.InProjectLockAsync(
            project.Id,
            async () =>
            {
                Environment environment = await RequireEnvironmentAsync(
                    project,
                    environmentKey,
                    ct
                );
                FlagDefinition flag =
                    await _flags.GetByKeyForUpdateAsync(project.Id, flagKey, ct)
                    ?? throw await MissingFlagAsync(project, flagKey, ct);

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

    private async Task<Environment> RequireEnvironmentAsync(
        Project project,
        string environmentKey,
        CancellationToken ct
    )
    {
        IReadOnlyList<Environment> environments = await _projects.GetEnvironmentsAsync(
            project.Id,
            ct
        );
        return environments.FirstOrDefault(e => e.Key == environmentKey)
            ?? throw new EnvironmentNotFoundException(project.Key, environmentKey);
    }

    /// <summary>
    /// 409 when the Key belongs to an archived Flag (a change to a retired Flag), otherwise 404. Archived
    /// Flags are left out of every read, so only the Key check can tell them apart.
    /// </summary>
    private async Task<BanderasException> MissingFlagAsync(
        Project project,
        string flagKey,
        CancellationToken ct
    ) =>
        await _flags.KeyExistsAsync(project.Id, flagKey, ct)
            ? new FlagDomainException($"Flag '{flagKey}' is archived and cannot be modified.")
            : new FlagNotFoundException(project.Key, flagKey);

    private async Task<Project> RequireProjectAsync(string projectKey, CancellationToken ct) =>
        await _projects.GetByKeyAsync(projectKey, ct)
        ?? throw new ProjectNotFoundException(projectKey);

    private static string Clean(string value) => InputSanitizer.Clean(value) ?? string.Empty;

    /// <summary>Empty after cleaning (including whitespace only) means no description.</summary>
    private static string? CleanDescription(string? description)
    {
        string? cleaned = InputSanitizer.Clean(description);
        return string.IsNullOrEmpty(cleaned) ? null : cleaned;
    }

    private static List<string> NormalizeTags(IReadOnlyList<string>? tags) =>
        [.. InputSanitizer.CleanCollection(tags).Select(t => t.ToLowerInvariant()).Distinct()];

    private static ProjectResponse ToResponse(Project project) =>
        new(project.Key, project.Name, project.CreatedAt);

    private static EnvironmentResponse ToResponse(Environment environment) =>
        new(environment.Key, environment.Name, environment.IsProduction, environment.CreatedAt);

    private static FlagDefinitionResponse ToResponse(
        FlagDefinition flag,
        IReadOnlyList<Environment> environments
    ) =>
        new(
            flag.Key,
            flag.Name,
            flag.Description,
            flag.Tags,
            [.. flag.Variations.Select(v => v.ToResponse())],
            flag.Salt,
            flag.CreatedAt,
            flag.UpdatedAt,
            [
                .. environments.Join(
                    flag.Configs,
                    environment => environment.Id,
                    config => config.EnvironmentId,
                    (environment, config) => ToResponse(config, environment.Key)
                ),
            ]
        );

    private static EnvironmentConfigResponse ToResponse(
        EnvironmentConfig config,
        string environmentKey
    )
    {
        using JsonDocument rollout = JsonDocument.Parse(config.Rollout);
        return new(environmentKey, config.IsOn, config.OffVariation, rollout.RootElement.Clone());
    }
}

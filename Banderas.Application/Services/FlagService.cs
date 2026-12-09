using Banderas.Application.DTOs;
using Banderas.Application.Validators;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Domain.Interfaces;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Application.Services;

/// <summary>
/// Flag definitions in a Project: create, list, get, update and archive. A Flag's config in one Environment
/// is <see cref="FlagConfigService"/>'s. Speaks only DTOs: no domain type crosses this boundary.
/// </summary>
public sealed class FlagService
{
    private readonly IProjectRepository _projects;
    private readonly IFlagDefinitionRepository _flags;

    public FlagService(IProjectRepository projects, IFlagDefinitionRepository flags)
    {
        _projects = projects;
        _flags = flags;
    }

    /// <summary>
    /// Creates a Flag and gives it a config in every Environment of the Project: off, with the first
    /// Variation as the Off Variation and an <c>everyone</c> rollout serving it.
    /// </summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="DuplicateFlagKeyException">
    /// The Key is taken in the Project, including by an archived Flag.
    /// </exception>
    public async Task<FlagDefinitionResponse> CreateFlagAsync(
        string projectKey,
        CreateFlagDefinitionRequest request,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        Project project = await _projects.GetRequiredAsync(projectKey, ct);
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
                return FlagDefinitionMappings.ToResponse(flag, environments);
            },
            ct
        );
    }

    /// <summary>The Project's non-archived Flags, ordered by Key.</summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    public async Task<IReadOnlyList<FlagDefinitionResponse>> GetFlagsAsync(
        string projectKey,
        CancellationToken ct = default
    )
    {
        Project project = await _projects.GetRequiredAsync(projectKey, ct);
        IReadOnlyList<Environment> environments = await _projects.GetEnvironmentsAsync(
            project.Id,
            ct
        );
        IReadOnlyList<FlagDefinition> flags = await _flags.GetAllAsync(project.Id, ct);
        return [.. flags.Select(flag => FlagDefinitionMappings.ToResponse(flag, environments))];
    }

    /// <summary>One Flag with its config in every Environment.</summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="FlagNotFoundException">No non-archived Flag has this Key.</exception>
    public async Task<FlagDefinitionResponse> GetFlagAsync(
        string projectKey,
        string flagKey,
        CancellationToken ct = default
    )
    {
        Project project = await _projects.GetRequiredAsync(projectKey, ct);
        FlagDefinition flag = await _flags.GetRequiredAsync(project, flagKey, ct);
        IReadOnlyList<Environment> environments = await _projects.GetEnvironmentsAsync(
            project.Id,
            ct
        );
        return FlagDefinitionMappings.ToResponse(flag, environments);
    }

    /// <summary>
    /// Updates a Flag's definition: Name, description, tags and Variations. A <see langword="null"/>
    /// description, tag list or menu leaves it unchanged. The Key and salt never change. The request has
    /// passed its validator.
    /// </summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="FlagNotFoundException">No Flag, archived or not, has this Key.</exception>
    /// <exception cref="VariationInUseException">
    /// A config uses a Variation key the new menu removes.
    /// </exception>
    /// <exception cref="FlagDomainException">
    /// The Flag is archived, or the Variations' kind changes while the Flag is on in an Environment.
    /// </exception>
    /// <exception cref="FlagConcurrencyException">The Flag changed concurrently.</exception>
    public async Task UpdateFlagAsync(
        string projectKey,
        string flagKey,
        UpdateFlagDefinitionRequest request,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);

        Project project = await _projects.GetRequiredAsync(projectKey, ct);

        // Under the Project lock, because the Variation-in-use check reads the configs while writing only the
        // definition: a config update committed in between could otherwise start using a removed Variation.
        await _projects.InProjectLockAsync(
            project.Id,
            async () =>
            {
                FlagDefinition flag = await _flags.GetRequiredForUpdateAsync(project, flagKey, ct);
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

    /// <summary>Archives a Flag in every Environment. Terminal: its Key is never reused.</summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="FlagNotFoundException">No non-archived Flag has this Key.</exception>
    /// <exception cref="FlagConcurrencyException">The Flag changed concurrently.</exception>
    public async Task ArchiveFlagAsync(
        string projectKey,
        string flagKey,
        CancellationToken ct = default
    )
    {
        Project project = await _projects.GetRequiredAsync(projectKey, ct);

        // Under the Project lock, so an Environment created at the same time never adds a config to a
        // Flag that is being archived.
        await _projects.InProjectLockAsync(
            project.Id,
            async () =>
            {
                // Not GetRequiredForUpdateAsync: archiving an archived Flag is a 404, not the 409 for a
                // change to a retired Flag. It is already gone, as for a read.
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

    private static string Clean(string value) => InputSanitizer.Clean(value) ?? string.Empty;

    /// <summary>Empty after cleaning (including whitespace only) means no description.</summary>
    private static string? CleanDescription(string? description)
    {
        string? cleaned = InputSanitizer.Clean(description);
        return string.IsNullOrEmpty(cleaned) ? null : cleaned;
    }

    private static List<string> NormalizeTags(IReadOnlyList<string>? tags) =>
        [.. InputSanitizer.CleanCollection(tags).Select(t => t.ToLowerInvariant()).Distinct()];
}

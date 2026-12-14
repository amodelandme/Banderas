using Banderas.Api.Infrastructure.Persistence;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Api.Features.Flags;

/// <summary>
/// Flag definitions in a Project: create, list, get, update and archive. A Flag's config in one Environment
/// is <see cref="FlagConfigService"/>'s. Speaks only DTOs: no domain type crosses this boundary.
/// </summary>
public sealed class FlagService
{
    private readonly ProjectRepository _projects;
    private readonly FlagDefinitionRepository _flags;
    private readonly AuditRepository _audit;

    public FlagService(
        ProjectRepository projects,
        FlagDefinitionRepository flags,
        AuditRepository audit
    )
    {
        _projects = projects;
        _flags = flags;
        _audit = audit;
    }

    /// <summary>
    /// Creates a Flag and gives it a config in every Environment of the Project: off, with the first
    /// Variation as the Off Variation and a rollout whose Fallthrough serves it, with no Rules.
    /// </summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="DuplicateFlagKeyException">
    /// The Key is taken in the Project, including by an archived Flag.
    /// </exception>
    public async Task<FlagDefinitionResponse> CreateFlagAsync(
        string projectKey,
        CreateFlagDefinitionRequest request,
        Caller caller,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(caller);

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
                    FlagDescription.Normalize(InputSanitizer.Clean(request.Description)),
                    FlagTags.Normalize(InputSanitizer.CleanCollection(request.Tags))
                );

                await _flags.AddAsync(flag, ct);
                _audit.Add(AuditTrail.FlagCreated(caller, project.Key, flag));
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
    /// <exception cref="ForbiddenException">
    /// The new menu changes the value of a Variation a config in an Environment marked as production uses, and
    /// <paramref name="caller"/> isn't an Admin. Checked before the Variation-in-use rule.
    /// </exception>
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
        Caller caller,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(caller);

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

                FlagDefinitionState before = AuditTrail.DefinitionOf(flag);

                // Null means no change for description, tags and Variations.
                IReadOnlyList<Variation> variations = request.Variations is null
                    ? flag.Variations
                    : [.. request.Variations.Select(v => v.ToDomain())];

                // Before the definition changes, so a refused caller changes nothing. After the archived
                // guard (an Archived Flag is 409 whatever the body) but before the Variation-in-use check,
                // as FlagConfigService checks the production rule first (403 before that 409).
                flag.EnsureNotArchived();
                EnsureMayChangeVariations(flag, variations, environments, caller);

                flag.UpdateDefinition(
                    Clean(request.Name),
                    request.Description is null
                        ? flag.Description
                        : FlagDescription.Normalize(InputSanitizer.Clean(request.Description)),
                    request.Tags is null
                        ? flag.Tags
                        : FlagTags.Normalize(InputSanitizer.CleanCollection(request.Tags)),
                    variations,
                    environments,
                    EngineVariationReader.Instance
                );

                // Only once the change succeeded, so a refused change leaves no entry.
                _audit.Add(AuditTrail.FlagUpdated(caller, project.Key, before, flag));
                await _flags.SaveChangesAsync(ct);
                return true;
            },
            ct
        );
    }

    /// <summary>
    /// The production rule for definitions (#148): only an Admin changes the value of a Variation that a config
    /// in an Environment marked as production uses, on or off, because the menu is shared and the change would
    /// reach production at once. The route's policy has already required at least Editor; this is the part it
    /// can't see, because only the loaded configs say what production uses.
    /// </summary>
    private static void EnsureMayChangeVariations(
        FlagDefinition flag,
        IReadOnlyList<Variation> variations,
        IReadOnlyList<Environment> environments,
        Caller caller
    )
    {
        if (caller.IsAtLeast(Role.Admin))
        {
            return;
        }

        IReadOnlyList<VariationUsage> uses = flag.ChangedVariationsUsedIn(
            variations,
            environments.Where(e => e.IsProduction),
            EngineVariationReader.Instance
        );
        if (uses.Count > 0)
        {
            string where = string.Join(
                ", ",
                uses.Select(use => $"'{use.Variation}' in '{use.Environment}'").Distinct()
            );
            throw new ForbiddenException(
                "Only an Admin can change the value of a Variation that an Environment marked as production "
                    + $"uses: {where}."
            );
        }
    }

    /// <summary>Archives a Flag in every Environment. Terminal: its Key is never reused.</summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="FlagNotFoundException">No Flag, archived or not, has this Key.</exception>
    /// <exception cref="FlagDomainException">The Flag is already archived.</exception>
    /// <exception cref="FlagConcurrencyException">The Flag changed concurrently.</exception>
    public async Task ArchiveFlagAsync(
        string projectKey,
        string flagKey,
        Caller caller,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(caller);

        Project project = await _projects.GetRequiredAsync(projectKey, ct);

        // Under the Project lock, so an Environment created at the same time never adds a config to a
        // Flag that is being archived.
        await _projects.InProjectLockAsync(
            project.Id,
            async () =>
            {
                FlagDefinition flag = await _flags.GetRequiredForUpdateAsync(project, flagKey, ct);
                flag.Archive();
                _audit.Add(AuditTrail.FlagArchived(caller, project.Key, flag.Key));
                await _flags.SaveChangesAsync(ct);
                return true;
            },
            ct
        );
    }

    private static string Clean(string value) => InputSanitizer.Clean(value) ?? string.Empty;
}

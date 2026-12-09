using Banderas.Application.DTOs;

namespace Banderas.Application.Interfaces;

/// <summary>
/// Management of Projects, Environments and Flags (flag definitions with their environment configs).
/// Speaks only DTOs: no domain type crosses this boundary.
/// </summary>
public interface IFlagManagementService
{
    /// <exception cref="Domain.Exceptions.DuplicateProjectKeyException">The key is taken.</exception>
    Task<ProjectResponse> CreateProjectAsync(
        CreateProjectRequest request,
        CancellationToken ct = default
    );

    /// <summary>All Projects, ordered by key.</summary>
    Task<IReadOnlyList<ProjectResponse>> GetProjectsAsync(CancellationToken ct = default);

    /// <exception cref="Domain.Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    Task<ProjectResponse> GetProjectAsync(string projectKey, CancellationToken ct = default);

    /// <exception cref="Domain.Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="Domain.Exceptions.DuplicateEnvironmentKeyException">The key is taken in the Project.</exception>
    /// <remarks>
    /// Every non-archived Flag in the Project gets a config in the new Environment: off, serving its first
    /// Variation.
    /// </remarks>
    Task<EnvironmentResponse> CreateEnvironmentAsync(
        string projectKey,
        CreateEnvironmentRequest request,
        CancellationToken ct = default
    );

    /// <summary>The Project's Environments, ordered by creation time.</summary>
    /// <exception cref="Domain.Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    Task<IReadOnlyList<EnvironmentResponse>> GetEnvironmentsAsync(
        string projectKey,
        CancellationToken ct = default
    );

    /// <summary>
    /// Creates a Flag and gives it a config in every Environment of the Project: off, with the first
    /// Variation as the Off Variation and an <c>everyone</c> rollout serving it.
    /// </summary>
    /// <exception cref="Domain.Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="Domain.Exceptions.DuplicateFlagKeyException">
    /// The Key is taken in the Project, including by an archived Flag.
    /// </exception>
    Task<FlagDefinitionResponse> CreateFlagAsync(
        string projectKey,
        CreateFlagDefinitionRequest request,
        CancellationToken ct = default
    );

    /// <summary>The Project's non-archived Flags, ordered by Key.</summary>
    /// <exception cref="Domain.Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    Task<IReadOnlyList<FlagDefinitionResponse>> GetFlagsAsync(
        string projectKey,
        CancellationToken ct = default
    );

    /// <summary>One Flag with its config in every Environment.</summary>
    /// <exception cref="Domain.Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="Domain.Exceptions.FlagNotFoundException">No non-archived Flag has this Key.</exception>
    Task<FlagDefinitionResponse> GetFlagAsync(
        string projectKey,
        string flagKey,
        CancellationToken ct = default
    );

    /// <summary>
    /// Updates a Flag's definition: Name, description, tags and Variations. A <see langword="null"/>
    /// description, tag list or menu leaves it unchanged. The Key and salt never change. The request has
    /// passed its validator.
    /// </summary>
    /// <exception cref="Domain.Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="Domain.Exceptions.FlagNotFoundException">No Flag, archived or not, has this Key.</exception>
    /// <exception cref="Domain.Exceptions.VariationInUseException">
    /// A config uses a Variation key the new menu removes.
    /// </exception>
    /// <exception cref="Domain.Exceptions.FlagDomainException">
    /// The Flag is archived, or the Variations' kind changes while the Flag is on in an Environment.
    /// </exception>
    /// <exception cref="Domain.Exceptions.FlagConcurrencyException">The Flag changed concurrently.</exception>
    Task UpdateFlagAsync(
        string projectKey,
        string flagKey,
        UpdateFlagDefinitionRequest request,
        CancellationToken ct = default
    );

    /// <summary>A Flag's config in one Environment.</summary>
    /// <exception cref="Domain.Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="Domain.Exceptions.EnvironmentNotFoundException">The Project has no Environment with this key.</exception>
    /// <exception cref="Domain.Exceptions.FlagNotFoundException">No non-archived Flag has this Key.</exception>
    Task<EnvironmentConfigResponse> GetConfigAsync(
        string projectKey,
        string flagKey,
        string environmentKey,
        CancellationToken ct = default
    );

    /// <summary>
    /// Replaces a Flag's config in one Environment: on/off, the Off Variation and the rollout. No other
    /// Environment changes. The request has passed its validator; this checks it against the Flag's menu.
    /// </summary>
    /// <exception cref="Domain.Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="Domain.Exceptions.EnvironmentNotFoundException">The Project has no Environment with this key.</exception>
    /// <exception cref="Domain.Exceptions.FlagNotFoundException">No Flag, archived or not, has this Key.</exception>
    /// <exception cref="Domain.Exceptions.FlagDomainException">The Flag is archived.</exception>
    /// <exception cref="Domain.Exceptions.BanderasValidationException">
    /// The Off Variation or a Variation the rollout serves isn't in the Flag's menu.
    /// </exception>
    /// <exception cref="Domain.Exceptions.FlagConcurrencyException">The config changed concurrently.</exception>
    Task UpdateConfigAsync(
        string projectKey,
        string flagKey,
        string environmentKey,
        UpdateEnvironmentConfigRequest request,
        CancellationToken ct = default
    );

    /// <summary>Archives a Flag in every Environment. Terminal: its Key is never reused.</summary>
    /// <exception cref="Domain.Exceptions.ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="Domain.Exceptions.FlagNotFoundException">No non-archived Flag has this Key.</exception>
    /// <exception cref="Domain.Exceptions.FlagConcurrencyException">The Flag changed concurrently.</exception>
    Task ArchiveFlagAsync(string projectKey, string flagKey, CancellationToken ct = default);
}

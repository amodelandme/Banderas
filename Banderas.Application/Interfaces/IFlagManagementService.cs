using Banderas.Application.DTOs;

namespace Banderas.Application.Interfaces;

/// <summary>
/// Management of Projects and Environments (and, from later Phase 2 tickets, flag definitions and
/// environment configs). Speaks only DTOs: no domain type crosses this boundary.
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
}

using Banderas.Api.Infrastructure.Persistence;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Api.Features.Projects;

/// <summary>
/// Projects and their Environments. Speaks only DTOs: no domain type crosses this boundary.
/// </summary>
public sealed class ProjectService
{
    private readonly ProjectRepository _projects;
    private readonly FlagDefinitionRepository _flags;
    private readonly AuditRepository _audit;

    public ProjectService(
        ProjectRepository projects,
        FlagDefinitionRepository flags,
        AuditRepository audit
    )
    {
        _projects = projects;
        _flags = flags;
        _audit = audit;
    }

    /// <exception cref="DuplicateProjectKeyException">The key is taken.</exception>
    public async Task<ProjectResponse> CreateProjectAsync(
        CreateProjectRequest request,
        Caller caller,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(caller);

        Project project = new(Clean(request.Key), Clean(request.Name));

        if (await _projects.ExistsAsync(project.Key, ct))
        {
            throw new DuplicateProjectKeyException(project.Key);
        }

        await _projects.AddAsync(project, ct);
        _audit.Add(AuditTrail.ProjectCreated(caller, project));
        await _projects.SaveChangesAsync(ct);
        return ToResponse(project);
    }

    /// <summary>All Projects, ordered by key.</summary>
    public async Task<IReadOnlyList<ProjectResponse>> GetProjectsAsync(
        CancellationToken ct = default
    )
    {
        IReadOnlyList<Project> projects = await _projects.GetAllAsync(ct);
        return [.. projects.Select(ToResponse)];
    }

    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    public async Task<ProjectResponse> GetProjectAsync(
        string projectKey,
        CancellationToken ct = default
    ) => ToResponse(await _projects.GetRequiredAsync(projectKey, ct));

    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="DuplicateEnvironmentKeyException">The key is taken in the Project.</exception>
    /// <remarks>
    /// Every non-archived Flag in the Project gets a config in the new Environment: off, serving its first
    /// Variation.
    /// </remarks>
    public async Task<EnvironmentResponse> CreateEnvironmentAsync(
        string projectKey,
        CreateEnvironmentRequest request,
        Caller caller,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(caller);

        Project project = await _projects.GetRequiredAsync(projectKey, ct);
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

                _audit.Add(AuditTrail.EnvironmentCreated(caller, project.Key, environment));

                await _projects.SaveChangesAsync(ct);
                return ToResponse(environment);
            },
            ct
        );
    }

    /// <summary>The Project's Environments, ordered by creation time.</summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    public async Task<IReadOnlyList<EnvironmentResponse>> GetEnvironmentsAsync(
        string projectKey,
        CancellationToken ct = default
    )
    {
        Project project = await _projects.GetRequiredAsync(projectKey, ct);
        IReadOnlyList<Environment> environments = await _projects.GetEnvironmentsAsync(
            project.Id,
            ct
        );
        return [.. environments.Select(ToResponse)];
    }

    private static string Clean(string value) => InputSanitizer.Clean(value) ?? string.Empty;

    private static ProjectResponse ToResponse(Project project) =>
        new(project.Key, project.Name, project.CreatedAt);

    private static EnvironmentResponse ToResponse(Environment environment) =>
        new(environment.Key, environment.Name, environment.IsProduction, environment.CreatedAt);
}

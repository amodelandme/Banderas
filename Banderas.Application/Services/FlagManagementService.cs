using Banderas.Application.DTOs;
using Banderas.Application.Interfaces;
using Banderas.Application.Validators;
using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Banderas.Domain.Interfaces;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Application.Services;

/// <inheritdoc cref="IFlagManagementService"/>
public sealed class FlagManagementService : IFlagManagementService
{
    private readonly IProjectRepository _projects;

    public FlagManagementService(IProjectRepository projects)
    {
        _projects = projects;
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

        if (await _projects.EnvironmentExistsAsync(project.Id, environment.Key, ct))
        {
            throw new DuplicateEnvironmentKeyException(project.Key, environment.Key);
        }

        await _projects.AddEnvironmentAsync(environment, ct);
        await _projects.SaveChangesAsync(ct);
        return ToResponse(environment);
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

    private async Task<Project> RequireProjectAsync(string projectKey, CancellationToken ct) =>
        await _projects.GetByKeyAsync(projectKey, ct)
        ?? throw new ProjectNotFoundException(projectKey);

    private static string Clean(string value) => InputSanitizer.Clean(value) ?? string.Empty;

    private static ProjectResponse ToResponse(Project project) =>
        new(project.Key, project.Name, project.CreatedAt);

    private static EnvironmentResponse ToResponse(Environment environment) =>
        new(environment.Key, environment.Name, environment.IsProduction, environment.CreatedAt);
}

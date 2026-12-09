using Banderas.Domain.Entities;
using Banderas.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Api.Infrastructure.Persistence;

/// <summary>Persistence for Projects and their Environments. Lookups are by key.</summary>
public sealed class ProjectRepository
{
    private readonly BanderasDbContext _context;

    public ProjectRepository(BanderasDbContext context)
    {
        _context = context;
    }

    /// <summary>All Projects, ordered by key.</summary>
    public async Task<IReadOnlyList<Project>> GetAllAsync(CancellationToken ct = default) =>
        await _context.Projects.AsNoTracking().OrderBy(p => p.Key).ToListAsync(ct);

    /// <summary>The Project with <paramref name="projectKey"/>, or <see langword="null"/>. Read-only.</summary>
    public async Task<Project?> GetByKeyAsync(string projectKey, CancellationToken ct = default) =>
        await _context.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Key == projectKey, ct);

    /// <summary>The Project with <paramref name="projectKey"/>. Read-only.</summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    public async Task<Project> GetRequiredAsync(
        string projectKey,
        CancellationToken ct = default
    ) => await GetByKeyAsync(projectKey, ct) ?? throw new ProjectNotFoundException(projectKey);

    public async Task<bool> ExistsAsync(string projectKey, CancellationToken ct = default) =>
        await _context.Projects.AnyAsync(p => p.Key == projectKey, ct);

    /// <summary>The Project's Environments, ordered by creation time.</summary>
    public async Task<IReadOnlyList<Environment>> GetEnvironmentsAsync(
        Guid projectId,
        CancellationToken ct = default
    ) =>
        await _context
            .Environments.AsNoTracking()
            .Where(e => e.ProjectId == projectId)
            .OrderBy(e => e.CreatedAt)
            .ThenBy(e => e.Key)
            .ToListAsync(ct);

    /// <summary>The <paramref name="project"/>'s Environment with <paramref name="environmentKey"/>. Read-only.</summary>
    /// <exception cref="EnvironmentNotFoundException">The Project has no Environment with this key.</exception>
    public async Task<Environment> GetRequiredEnvironmentAsync(
        Project project,
        string environmentKey,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(project);

        return await _context
                .Environments.AsNoTracking()
                .FirstOrDefaultAsync(e => e.ProjectId == project.Id && e.Key == environmentKey, ct)
            ?? throw new EnvironmentNotFoundException(project.Key, environmentKey);
    }

    public async Task<bool> EnvironmentExistsAsync(
        Guid projectId,
        string environmentKey,
        CancellationToken ct = default
    ) =>
        await _context.Environments.AnyAsync(
            e => e.ProjectId == projectId && e.Key == environmentKey,
            ct
        );

    /// <summary>
    /// Runs <paramref name="work"/> in one transaction that holds the Project's lock, and commits when it
    /// returns. Operations that keep "one config per Flag and Environment" true (Flag create, Environment
    /// create, archive) take this lock, so they take turns within a Project. Do every read the work depends
    /// on inside <paramref name="work"/>, after the lock is held: only then does it see what the previous
    /// holder committed.
    /// </summary>
    public async Task<T> InProjectLockAsync<T>(
        Guid projectId,
        Func<Task<T>> work,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(work);

        // Rolled back on dispose unless committed.
        await using IDbContextTransaction transaction =
            await _context.Database.BeginTransactionAsync(ct);

        // FOR NO KEY UPDATE conflicts only with itself and stronger locks, not with the KEY SHARE lock a
        // foreign-key check takes, so inserts that only reference the Project aren't blocked.
        await _context.Database.ExecuteSqlAsync(
            $"""SELECT 1 FROM projects WHERE "Id" = {projectId} FOR NO KEY UPDATE""",
            ct
        );

        T result = await work();
        await transaction.CommitAsync(ct);
        return result;
    }

    public async Task AddAsync(Project project, CancellationToken ct = default) =>
        await _context.Projects.AddAsync(project, ct);

    public async Task AddEnvironmentAsync(
        Environment environment,
        CancellationToken ct = default
    ) => await _context.Environments.AddAsync(environment, ct);

    /// <summary>
    /// Saves pending changes. A unique-key race that slips past the exists checks surfaces as
    /// <see cref="DuplicateProjectKeyException"/> or
    /// <see cref="DuplicateEnvironmentKeyException"/>.
    /// </summary>
    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        // Captured before saving: a concurrent request can race past the exists check, and then the
        // unique index (Postgres 23505) names which key was taken.
        List<Project> addedProjects = AddedEntities<Project>();
        List<Environment> addedEnvironments = AddedEntities<Environment>();

        try
        {
            await _context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException
                    is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
            )
        {
            if (pg.ConstraintName == ProjectConfiguration.KeyIndexName && addedProjects.Count == 1)
            {
                throw new DuplicateProjectKeyException(addedProjects[0].Key);
            }

            if (
                pg.ConstraintName == EnvironmentConfiguration.KeyIndexName
                && addedEnvironments.Count == 1
            )
            {
                Environment environment = addedEnvironments[0];
                string projectKey = await _context
                    .Projects.Where(p => p.Id == environment.ProjectId)
                    .Select(p => p.Key)
                    .SingleAsync(CancellationToken.None);
                throw new DuplicateEnvironmentKeyException(projectKey, environment.Key);
            }

            throw;
        }
    }

    private List<T> AddedEntities<T>()
        where T : class =>
        [
            .. _context
                .ChangeTracker.Entries<T>()
                .Where(e => e.State == EntityState.Added)
                .Select(e => e.Entity),
        ];
}

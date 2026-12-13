using Banderas.Api.Infrastructure.Persistence;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Api.Features.SdkKeys;

/// <summary>
/// An Environment's SDK Keys (#126): create, list, revoke. Keys are made only when an Admin asks, never with an
/// Environment or by seeding. Speaks only DTOs: no domain type crosses this boundary.
/// </summary>
public sealed class SdkKeyService
{
    private readonly ProjectRepository _projects;
    private readonly SdkKeyRepository _keys;
    private readonly AuditRepository _audit;

    public SdkKeyService(ProjectRepository projects, SdkKeyRepository keys, AuditRepository audit)
    {
        _projects = projects;
        _keys = keys;
        _audit = audit;
    }

    /// <summary>Issues a key. The response is the only place the key itself ever appears.</summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="EnvironmentNotFoundException">The Project has no Environment with this key.</exception>
    /// <exception cref="SdkKeyLimitException">The Environment already has two active keys of this kind.</exception>
    public async Task<CreatedSdkKeyResponse> CreateAsync(
        string projectKey,
        string environmentKey,
        CreateSdkKeyRequest request,
        Caller caller,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(caller);

        (Project project, Environment environment) = await GetEnvironmentAsync(
            projectKey,
            environmentKey,
            ct
        );
        SdkKeyKind kind = SdkKeyKinds.Parse(request.Kind);
        string? label = SdkKeyLabel.Normalize(InputSanitizer.Clean(request.Label));

        // Under the Project lock, so two requests can't both count one active key and add a second and third.
        return await _projects.InProjectLockAsync(
            project.Id,
            async () =>
            {
                if (
                    await _keys.CountActiveAsync(environment.Id, kind, ct)
                    >= SdkKey.MaxActivePerKind
                )
                {
                    throw new SdkKeyLimitException(project.Key, environment.Key, kind);
                }

                (SdkKey key, string secret) = SdkKey.Issue(environment, kind, label);
                await _keys.AddAsync(key, ct);
                _audit.Add(AuditTrail.SdkKeyCreated(caller, project.Key, environment.Key, key));
                await _keys.SaveChangesAsync(ct);

                return new CreatedSdkKeyResponse(
                    key.Id,
                    key.Kind.ToString(),
                    key.Label,
                    key.Hint,
                    secret,
                    key.CreatedAt
                );
            },
            ct
        );
    }

    /// <summary>The Environment's keys, revoked ones included, oldest first.</summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="EnvironmentNotFoundException">The Project has no Environment with this key.</exception>
    public async Task<IReadOnlyList<SdkKeyResponse>> GetAllAsync(
        string projectKey,
        string environmentKey,
        CancellationToken ct = default
    )
    {
        (Project project, Environment environment) = await GetEnvironmentAsync(
            projectKey,
            environmentKey,
            ct
        );

        IReadOnlyList<SdkKey> keys = await _keys.GetForEnvironmentAsync(environment.Id, ct);
        return [.. keys.Select(ToResponse)];
    }

    /// <summary>
    /// Revokes a key: refused from the next request on. Revoking a revoked key changes nothing and adds no audit
    /// entry, so a retried DELETE is safe.
    /// </summary>
    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="EnvironmentNotFoundException">The Project has no Environment with this key.</exception>
    /// <exception cref="SdkKeyNotFoundException">The Environment has no key with this ID.</exception>
    public async Task RevokeAsync(
        string projectKey,
        string environmentKey,
        Guid id,
        Caller caller,
        CancellationToken ct = default
    )
    {
        ArgumentNullException.ThrowIfNull(caller);

        (Project project, Environment environment) = await GetEnvironmentAsync(
            projectKey,
            environmentKey,
            ct
        );
        // Under the Project lock, so of two DELETEs at once only the first sees an active key and writes the
        // audit entry; the second waits, then reads the key as revoked.
        await _projects.InProjectLockAsync(
            project.Id,
            async () =>
            {
                SdkKey key = await _keys.GetRequiredForUpdateAsync(project, environment, id, ct);
                if (key.Revoke(DateTime.UtcNow))
                {
                    _audit.Add(AuditTrail.SdkKeyRevoked(caller, project.Key, environment.Key, key));
                    await _keys.SaveChangesAsync(ct);
                }

                return key.RevokedAt;
            },
            ct
        );
    }

    /// <exception cref="ProjectNotFoundException">No Project has this key.</exception>
    /// <exception cref="EnvironmentNotFoundException">The Project has no Environment with this key.</exception>
    private async Task<(Project Project, Environment Environment)> GetEnvironmentAsync(
        string projectKey,
        string environmentKey,
        CancellationToken ct
    )
    {
        Project project = await _projects.GetRequiredAsync(projectKey, ct);
        return (project, await _projects.GetRequiredEnvironmentAsync(project, environmentKey, ct));
    }

    private static SdkKeyResponse ToResponse(SdkKey key) =>
        new(
            key.Id,
            key.Kind.ToString(),
            key.Label,
            key.Hint,
            key.CreatedAt,
            key.LastUsedAt,
            key.RevokedAt
        );
}

using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// Guards route parameters against values that do not conform to their
/// allowlist. Called at the top of controller actions, before any service
/// logic runs, for every {project}, {environment} and {key} route segment.
/// </summary>
public static class RouteParameterGuard
{
    /// <summary>
    /// Throws <see cref="BanderasValidationException"/> (400) unless <paramref name="project"/>
    /// matches <see cref="ScopeKey.Pattern"/>, exactly as given.
    /// </summary>
    public static void ValidateProjectKey(string project) => ValidateScopeKey(project, "Project");

    /// <summary>
    /// Throws <see cref="BanderasValidationException"/> (400) unless <paramref name="environment"/>
    /// matches <see cref="ScopeKey.Pattern"/>, exactly as given.
    /// </summary>
    public static void ValidateEnvironmentKey(string environment) =>
        ValidateScopeKey(environment, "Environment");

    /// <summary>
    /// Throws <see cref="BanderasValidationException"/> (400) unless <paramref name="key"/> matches
    /// <see cref="FlagKey.Pattern"/>, exactly as given.
    /// </summary>
    public static void ValidateFlagKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (!FlagKey.IsValid(key))
        {
            throw new BanderasValidationException($"Flag Key must be {FlagKey.Description}.");
        }
    }

    private static void ValidateScopeKey(string key, string scope)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (!ScopeKey.IsValid(key))
        {
            throw new BanderasValidationException($"{scope} key must be {ScopeKey.Description}.");
        }
    }
}

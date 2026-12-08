using System.Text.RegularExpressions;
using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;

namespace Banderas.Api.Helpers;

/// <summary>
/// Guards route parameters against values that do not conform to their
/// allowlist. Called at the top of controller actions, before any service
/// logic runs, for every {name}, {project} and {environment} route segment.
/// </summary>
public static partial class RouteParameterGuard
{
    [GeneratedRegex(@"^[a-zA-Z0-9\-_]+$")]
    private static partial Regex NamePattern();

    /// <summary>
    /// Throws <see cref="BanderasValidationException"/> if <paramref name="name"/>
    /// contains characters outside the allowed set (letters, digits, hyphens,
    /// underscores). Callers should return the resulting 400 response immediately.
    /// </summary>
    /// <exception cref="BanderasValidationException">
    /// Thrown when <paramref name="name"/> fails the allowlist check.
    /// </exception>
    public static void ValidateName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (!NamePattern().IsMatch(name))
        {
            throw new BanderasValidationException(
                "Flag name may only contain letters, numbers, hyphens, and underscores."
            );
        }
    }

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

    private static void ValidateScopeKey(string key, string scope)
    {
        ArgumentNullException.ThrowIfNull(key);

        if (!ScopeKey.IsValid(key))
        {
            throw new BanderasValidationException(
                $"{scope} key must be 1–50 lowercase letters, digits or hyphens, starting with a letter or digit."
            );
        }
    }
}

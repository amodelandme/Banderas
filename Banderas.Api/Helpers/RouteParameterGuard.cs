using System.Text.RegularExpressions;
using Banderas.Domain.Exceptions;

namespace Banderas.Api.Helpers;

/// <summary>
/// Guards route parameters against values that do not conform to the
/// flag name allowlist. Called at the top of controller actions that
/// accept a {name} route segment before any service logic runs.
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
}

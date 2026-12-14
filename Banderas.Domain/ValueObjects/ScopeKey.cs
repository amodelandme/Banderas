using System.Text.RegularExpressions;

namespace Banderas.Domain.ValueObjects;

/// <summary>
/// The key rule shared by Projects and Environments: lowercase letters, digits and hyphens, starting
/// with a letter or digit, 1–50 characters. Keys are immutable once created.
/// </summary>
public static partial class ScopeKey
{
    /// <summary>The key pattern, for messages and documentation.</summary>
    public const string Pattern = @"^[a-z0-9][a-z0-9-]{0,49}\z";

    /// <summary>The longest key, in characters (the pattern's 1 + 49).</summary>
    public const int MaxLength = 50;

    /// <summary>The rule in words, for error messages.</summary>
    public const string Description =
        "1–50 lowercase letters, digits or hyphens, starting with a letter or digit";

    [GeneratedRegex(Pattern, RegexOptions.CultureInvariant)]
    private static partial Regex KeyRegex();

    /// <summary>Whether <paramref name="key"/> is a valid Project or Environment key, exactly as given.</summary>
    public static bool IsValid(string? key) => key is not null && KeyRegex().IsMatch(key);
}

using System.Text.RegularExpressions;

namespace Banderas.Domain.ValueObjects;

/// <summary>
/// The Flag Key rule (ADR-0001): lowercase letters, digits, dots, hyphens and underscores, starting with
/// a letter or digit, 1–100 characters. Dots allow namespacing (<c>checkout.new-header</c>). A Flag Key
/// can't contain <c>:</c>, the bucketing separator (ADR-0006). Keys are immutable and never reused.
/// </summary>
public static partial class FlagKey
{
    /// <summary>The key pattern, for messages and documentation.</summary>
    public const string Pattern = @"^[a-z0-9][a-z0-9._-]{0,99}\z";

    /// <summary>The longest key, in characters (the pattern's 1 + 99).</summary>
    public const int MaxLength = 100;

    /// <summary>The rule in words, for error messages.</summary>
    public const string Description =
        "1–100 lowercase letters, digits, dots, hyphens or underscores, starting with a letter or digit";

    [GeneratedRegex(Pattern, RegexOptions.CultureInvariant)]
    private static partial Regex KeyRegex();

    /// <summary>Whether <paramref name="key"/> is a valid Flag Key, exactly as given.</summary>
    public static bool IsValid(string? key) => key is not null && KeyRegex().IsMatch(key);
}

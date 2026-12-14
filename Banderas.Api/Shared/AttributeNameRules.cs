using System.Text.RegularExpressions;

namespace Banderas.Api.Shared;

/// <summary>
/// The rule for an Attribute name (spec #154), checked where Attributes are written: in a Condition when a
/// config is saved (<see cref="EnvironmentConfigRules"/>) and in an evaluate request's <c>attributes</c>. The
/// engine checks neither, so the rule can be relaxed later without breaking installed SDKs.
/// </summary>
internal static partial class AttributeNameRules
{
    /// <summary>The longest Attribute name, in characters.</summary>
    public const int MaxLength = 100;

    /// <summary>
    /// A letter or <c>_</c>, then letters, digits, <c>_</c>, <c>.</c> or <c>-</c>. Anchored with <c>\z</c>,
    /// never <c>$</c>, which also matches before a final newline (KI-010).
    /// </summary>
    public const string Pattern = @"^[A-Za-z_][A-Za-z0-9_.-]*\z";

    /// <summary>The rule in words, for error messages and the API docs.</summary>
    public static readonly string Description =
        $"1–{MaxLength} characters: a letter or '_', then letters, digits, '_', '.' or '-'";

    /// <summary>Whether <paramref name="name"/> is a valid Attribute name.</summary>
    public static bool IsValid(string? name) =>
        name is { Length: > 0 and <= MaxLength } && NameRegex().IsMatch(name);

    [GeneratedRegex(Pattern, RegexOptions.CultureInvariant)]
    private static partial Regex NameRegex();
}

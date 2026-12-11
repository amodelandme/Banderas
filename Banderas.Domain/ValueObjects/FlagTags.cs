using System.Text.RegularExpressions;

namespace Banderas.Domain.ValueObjects;

/// <summary>
/// The Flag tag rule: at most 20 tags, each 1–50 lowercase letters, digits, hyphens or underscores, no
/// duplicates. Callers clean the raw text first (as for <see cref="FlagName"/>), then <see cref="Normalize"/> it.
/// </summary>
public static partial class FlagTags
{
    /// <summary>The most tags a Flag can have, counted after <see cref="Normalize"/>.</summary>
    public const int MaxCount = 20;

    /// <summary>The longest tag, in characters.</summary>
    public const int MaxLength = 50;

    /// <summary>The characters a normalized tag may contain.</summary>
    public const string Pattern = @"^[a-z0-9_-]+\z";

    [GeneratedRegex(Pattern, RegexOptions.CultureInvariant)]
    private static partial Regex TagRegex();

    /// <summary>
    /// Lowercases each already-cleaned tag and drops duplicates, keeping the first occurrence's order.
    /// <see langword="null"/> is no tags.
    /// </summary>
    public static IReadOnlyList<string> Normalize(IEnumerable<string>? cleanedTags) =>
        cleanedTags is null
            ? []
            : [.. cleanedTags.Select(NormalizeTag).Distinct(StringComparer.Ordinal)];

    /// <summary>One already-cleaned tag, normalized: lowercased.</summary>
    public static string NormalizeTag(string cleanedTag)
    {
        ArgumentNullException.ThrowIfNull(cleanedTag);
        return cleanedTag.ToLowerInvariant();
    }

    /// <summary>Whether <paramref name="tag"/> uses only the characters <see cref="Pattern"/> allows, exactly as given.</summary>
    public static bool HasValidCharacters(string? tag) =>
        tag is not null && TagRegex().IsMatch(tag);

    /// <summary>Whether <paramref name="tag"/> is a valid normalized tag, exactly as given.</summary>
    public static bool IsValidTag(string? tag) =>
        tag is { Length: <= MaxLength } && HasValidCharacters(tag);

    /// <summary>
    /// Whether <paramref name="tags"/> is a valid normalized tag list, exactly as given: at most
    /// <see cref="MaxCount"/> valid tags and no duplicates.
    /// </summary>
    public static bool IsValid(IReadOnlyList<string>? tags) =>
        tags is not null
        && tags.Count <= MaxCount
        && tags.All(IsValidTag)
        && tags.Distinct(StringComparer.Ordinal).Count() == tags.Count;
}

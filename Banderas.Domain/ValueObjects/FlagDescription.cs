namespace Banderas.Domain.ValueObjects;

/// <summary>
/// The Flag description rule: optional free text of at most 500 characters. No description is
/// <see langword="null"/>, never blank. Callers clean the raw text first, then <see cref="Normalize"/> it.
/// </summary>
public static class FlagDescription
{
    /// <summary>The longest description, in characters.</summary>
    public const int MaxLength = 500;

    /// <summary>An already-cleaned description, normalized: empty means no description.</summary>
    public static string? Normalize(string? cleanedDescription) =>
        string.IsNullOrEmpty(cleanedDescription) ? null : cleanedDescription;

    /// <summary>Whether <paramref name="description"/> is a valid normalized description, exactly as given.</summary>
    public static bool IsValid(string? description) =>
        description is null
        || (!string.IsNullOrWhiteSpace(description) && description.Length <= MaxLength);
}

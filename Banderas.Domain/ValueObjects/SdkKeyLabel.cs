namespace Banderas.Domain.ValueObjects;

/// <summary>
/// The SDK Key label rule: optional free text of at most 100 characters, naming where the key is used. No label
/// is <see langword="null"/>, never blank. Callers clean the raw text first, then <see cref="Normalize"/> it.
/// </summary>
public static class SdkKeyLabel
{
    /// <summary>The longest label, in characters.</summary>
    public const int MaxLength = 100;

    /// <summary>An already-cleaned label, normalized: empty means no label.</summary>
    public static string? Normalize(string? cleanedLabel) =>
        string.IsNullOrEmpty(cleanedLabel) ? null : cleanedLabel;

    /// <summary>Whether <paramref name="label"/> is a valid normalized label, exactly as given.</summary>
    public static bool IsValid(string? label) =>
        label is null || (!string.IsNullOrWhiteSpace(label) && label.Length <= MaxLength);
}

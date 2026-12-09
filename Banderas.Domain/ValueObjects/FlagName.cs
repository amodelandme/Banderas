namespace Banderas.Domain.ValueObjects;

/// <summary>The Flag Name rule: free display text, 1–200 characters, not blank, not unique.</summary>
public static class FlagName
{
    /// <summary>The longest Name, in characters.</summary>
    public const int MaxLength = 200;

    /// <summary>Whether <paramref name="name"/> is a valid Flag Name, exactly as given.</summary>
    public static bool IsValid(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= MaxLength;
}

namespace Banderas.Domain.ValueObjects;

/// <summary>The display Name rule shared by Projects and Environments: 1–200 characters, not blank.</summary>
public static class ScopeName
{
    /// <summary>The longest Name, in characters.</summary>
    public const int MaxLength = 200;

    /// <summary>Whether <paramref name="name"/> is a valid Name, exactly as given.</summary>
    public static bool IsValid(string? name) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= MaxLength;
}

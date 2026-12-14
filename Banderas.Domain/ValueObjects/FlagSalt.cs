using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Banderas.Domain.ValueObjects;

/// <summary>
/// A Flag's salt: 16 random bytes from a cryptographic generator, written as 32 lowercase hex
/// characters. It is an input to bucketing (ADR-0006), so it is set once by the server and never changes.
/// </summary>
public static partial class FlagSalt
{
    /// <summary>The number of random bytes.</summary>
    public const int ByteCount = 16;

    /// <summary>The length of the hex text, in characters.</summary>
    public const int Length = ByteCount * 2;

    /// <summary>The salt pattern: exactly <see cref="Length"/> lowercase hex characters.</summary>
    public const string Pattern = @"^[0-9a-f]{32}\z";

    [GeneratedRegex(Pattern, RegexOptions.CultureInvariant)]
    private static partial Regex SaltRegex();

    /// <summary>A new salt from <see cref="RandomNumberGenerator"/>.</summary>
    public static string Generate() =>
        Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(ByteCount));

    /// <summary>Whether <paramref name="salt"/> is 32 lowercase hex characters.</summary>
    public static bool IsValid(string? salt) => salt is not null && SaltRegex().IsMatch(salt);
}

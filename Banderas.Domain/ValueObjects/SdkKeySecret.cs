using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Banderas.Domain.Enums;

namespace Banderas.Domain.ValueObjects;

/// <summary>
/// The text of an SDK Key: a kind prefix (<c>bnd_srv_</c> or <c>bnd_cli_</c>, so secret scanners can find a
/// leaked key) and 32 bytes from <see cref="RandomNumberGenerator"/> in base64url. Only its SHA-256 is stored.
/// A slow hash (bcrypt, Argon2) isn't needed: a random 32-byte secret can't be guessed (ADR-0007).
/// </summary>
public static class SdkKeySecret
{
    public const string ServerPrefix = "bnd_srv_";
    public const string ClientPrefix = "bnd_cli_";

    /// <summary>The number of random bytes after the prefix.</summary>
    public const int ByteCount = 32;

    /// <summary>The number of characters the hint keeps: the key's last four.</summary>
    public const int HintLength = 4;

    /// <summary>A new key of <paramref name="kind"/>.</summary>
    public static string Generate(SdkKeyKind kind) =>
        PrefixOf(kind) + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(ByteCount));

    /// <summary>The SHA-256 of the whole key, prefix included, as UTF-8: what is stored and looked up.</summary>
    public static byte[] Hash(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return SHA256.HashData(Encoding.UTF8.GetBytes(key));
    }

    /// <summary>
    /// Whether <paramref name="token"/> starts like an SDK Key. Says nothing about whether the key exists: only
    /// the lookup by hash does.
    /// </summary>
    public static bool HasKnownPrefix(string token) =>
        token.StartsWith(ServerPrefix, StringComparison.Ordinal)
        || token.StartsWith(ClientPrefix, StringComparison.Ordinal);

    /// <summary>The part of the key that may be shown again: its last <see cref="HintLength"/> characters.</summary>
    public static string HintOf(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key[^HintLength..];
    }

    private static string PrefixOf(SdkKeyKind kind) =>
        kind switch
        {
            SdkKeyKind.Server => ServerPrefix,
            SdkKeyKind.Client => ClientPrefix,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
        };
}

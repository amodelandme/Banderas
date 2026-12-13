using Banderas.Domain.Enums;
using Banderas.Domain.ValueObjects;

namespace Banderas.Domain.Entities;

/// <summary>
/// A credential that lets an application call Banderas for one Environment (ADR-0007, #126). It belongs to the
/// Environment, not to a person or an app. Only the key's SHA-256 and a four-character hint are kept: the full
/// key exists once, in what <see cref="Issue"/> returns.
/// </summary>
public sealed class SdkKey
{
    /// <summary>How many active keys of each kind an Environment may have: enough to rotate without an outage.</summary>
    public const int MaxActivePerKind = 2;

    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid EnvironmentId { get; private set; }
    public SdkKeyKind Kind { get; private set; }

    /// <summary>Where the key is used, already cleaned; <see langword="null"/> for none.</summary>
    public string? Label { get; private set; }

    /// <summary>The SHA-256 of the whole key (<see cref="SdkKeySecret.Hash"/>).</summary>
    public byte[] Hash { get; private set; }

    /// <summary>The key's last four characters, so a person can tell keys apart.</summary>
    public string Hint { get; private set; }

    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;

    /// <summary>The last time the key was accepted on a request for its Environment, recorded at most once a minute.</summary>
    public DateTime? LastUsedAt { get; private set; }

    /// <summary>When the key was revoked; it is refused from the next request on.</summary>
    public DateTime? RevokedAt { get; private set; }

    public bool IsActive => RevokedAt is null;

    private SdkKey(Environment environment, SdkKeyKind kind, string? label, string secret)
    {
        EnvironmentId = environment.Id;
        Kind = kind;
        Label = label;
        Hash = SdkKeySecret.Hash(secret);
        Hint = SdkKeySecret.HintOf(secret);
    }

    private SdkKey() // EF Core target
    {
        Hash = [];
        Hint = string.Empty;
    }

    /// <summary>A new key for <paramref name="environment"/>, and its full text, which is never stored.</summary>
    /// <param name="environment">The Environment the key is for.</param>
    /// <param name="kind">A Server Key or a Client Key.</param>
    /// <param name="label">Already cleaned and normalized (<see cref="SdkKeyLabel"/>); <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentException">
    /// The kind is undefined or the label invalid: the validator checks both first, so this is a programming error.
    /// </exception>
    public static (SdkKey Key, string Secret) Issue(
        Environment environment,
        SdkKeyKind kind,
        string? label
    )
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
        }

        if (!SdkKeyLabel.IsValid(label))
        {
            throw new ArgumentException(
                $"A label is 1–{SdkKeyLabel.MaxLength} characters and not blank, or null.",
                nameof(label)
            );
        }

        string secret = SdkKeySecret.Generate(kind);
        return (new SdkKey(environment, kind, label, secret), secret);
    }

    /// <summary>
    /// Revokes the key at <paramref name="now"/>. Revoking is final and happens once: a second call changes
    /// nothing and returns <see langword="false"/>.
    /// </summary>
    public bool Revoke(DateTime now)
    {
        if (RevokedAt is not null)
        {
            return false;
        }

        RevokedAt = now;
        return true;
    }
}

using System.Security.Cryptography;
using System.Text;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.ValueObjects;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.Domain;

/// <summary>Issuing and revoking SDK Keys (#126): the key's format, its hint and its stored hash.</summary>
[Trait("Category", "Unit")]
public sealed class SdkKeyTests
{
    private static readonly Environment Staging = new(
        new Project("default", "Default"),
        "staging",
        "Staging",
        isProduction: false
    );

    [Theory]
    [InlineData(SdkKeyKind.Server, "bnd_srv_")]
    [InlineData(SdkKeyKind.Client, "bnd_cli_")]
    public void Issue_GivesAPrefixedKeyOf32RandomBytesInBase64Url(SdkKeyKind kind, string prefix)
    {
        (SdkKey key, string secret) = SdkKey.Issue(Staging, kind, label: null);

        secret.ShouldStartWith(prefix, Case.Sensitive);
        // 32 bytes are 43 base64url characters, without padding.
        secret.Length.ShouldBe(prefix.Length + 43);
        Convert.FromBase64String(ToBase64(secret[prefix.Length..])).Length.ShouldBe(32);
        key.Kind.ShouldBe(kind);
        key.EnvironmentId.ShouldBe(Staging.Id);
    }

    [Fact]
    public void Issue_StoresTheSha256OfTheWholeKey_NeverTheKeyItself()
    {
        (SdkKey key, string secret) = SdkKey.Issue(Staging, SdkKeyKind.Server, label: null);

        key.Hash.ShouldBe(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
        SdkKeySecret.Hash(secret).ShouldBe(key.Hash);
    }

    [Fact]
    public void Issue_KeepsTheLastFourCharactersAsTheHint()
    {
        (SdkKey key, string secret) = SdkKey.Issue(Staging, SdkKeyKind.Client, "web");

        key.Hint.ShouldBe(secret[^4..]);
        key.Label.ShouldBe("web");
    }

    [Fact]
    public void Issue_TwiceGivesDifferentKeys()
    {
        (_, string first) = SdkKey.Issue(Staging, SdkKeyKind.Server, label: null);
        (_, string second) = SdkKey.Issue(Staging, SdkKeyKind.Server, label: null);

        first.ShouldNotBe(second);
    }

    [Fact]
    public void Issue_StartsActive_AndUnused()
    {
        (SdkKey key, _) = SdkKey.Issue(Staging, SdkKeyKind.Server, label: null);

        key.IsActive.ShouldBeTrue();
        key.LastUsedAt.ShouldBeNull();
        key.RevokedAt.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Issue_RejectsABlankLabel(string label)
    {
        // Callers normalize: no label is null, never blank.
        Should.Throw<ArgumentException>(() => SdkKey.Issue(Staging, SdkKeyKind.Server, label));
    }

    [Fact]
    public void Issue_RejectsALabelOverTheLimit()
    {
        Should.Throw<ArgumentException>(() =>
            SdkKey.Issue(Staging, SdkKeyKind.Server, new string('a', SdkKeyLabel.MaxLength + 1))
        );
    }

    [Fact]
    public void Revoke_RecordsTheTime_OnceOnly()
    {
        (SdkKey key, _) = SdkKey.Issue(Staging, SdkKeyKind.Server, label: null);
        DateTime first = new(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc);

        key.Revoke(first).ShouldBeTrue();
        key.Revoke(first.AddHours(1)).ShouldBeFalse();

        key.IsActive.ShouldBeFalse();
        key.RevokedAt.ShouldBe(first);
    }

    [Theory]
    [InlineData("bnd_srv_abc", true)]
    [InlineData("bnd_cli_abc", true)]
    [InlineData("bnd_xyz_abc", false)]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.e30.sig", false)]
    [InlineData("", false)]
    public void HasKnownPrefix_RecognizesOnlyTheTwoKinds(string token, bool expected)
    {
        SdkKeySecret.HasKnownPrefix(token).ShouldBe(expected);
    }

    private static string ToBase64(string base64Url)
    {
        string padded = base64Url.Replace('-', '+').Replace('_', '/');
        return padded.PadRight(padded.Length + ((4 - (padded.Length % 4)) % 4), '=');
    }
}

using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;
using Shouldly;

namespace Banderas.Tests.Domain.ValueObjects;

/// <summary>
/// KI-010: in .NET, <c>$</c> also matches just before a final <c>\n</c>, so a pattern ending in
/// <c>$</c> accepts <c>"on\n"</c>. Every key pattern ends in <c>\z</c> instead.
/// </summary>
[Trait("Category", "Unit")]
public sealed class KeyPatternAnchorTests
{
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void VariationKey_WithTrailingNewline_IsRejected(string newline)
    {
        Variation.IsValidKey("on" + newline).ShouldBeFalse();
        Should.Throw<FlagDomainException>(() =>
            new Variation("on" + newline, VariationKind.Boolean, "true")
        );
    }

    [Fact]
    public void FlagKey_WithTrailingNewline_IsRejected() =>
        FlagKey.IsValid("checkout.new-header\n").ShouldBeFalse();

    [Fact]
    public void ScopeKey_WithTrailingNewline_IsRejected() =>
        ScopeKey.IsValid("production\n").ShouldBeFalse();

    [Fact]
    public void FlagSalt_WithTrailingNewline_IsRejected() =>
        FlagSalt.IsValid(FlagSalt.Generate() + "\n").ShouldBeFalse();

    [Fact]
    public void ValidValues_StillMatch()
    {
        Variation.IsValidKey("on").ShouldBeTrue();
        FlagKey.IsValid("checkout.new-header").ShouldBeTrue();
        ScopeKey.IsValid("production").ShouldBeTrue();
        FlagSalt.IsValid(FlagSalt.Generate()).ShouldBeTrue();
    }

    [Fact]
    public void FlagSaltPattern_MatchesItsLength() =>
        FlagSalt.Pattern.ShouldContain($"{{{FlagSalt.Length}}}", Case.Sensitive);

    [Theory]
    [InlineData(Variation.KeyPattern)]
    [InlineData(FlagKey.Pattern)]
    [InlineData(ScopeKey.Pattern)]
    [InlineData(FlagSalt.Pattern)]
    [InlineData(FlagTags.Pattern)]
    public void EveryKeyPattern_IsAnchoredWithBackslashZ(string pattern)
    {
        pattern.ShouldStartWith("^");
        pattern.ShouldEndWith(@"\z");
    }
}

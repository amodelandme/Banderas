using Banderas.Domain.ValueObjects;
using Shouldly;

namespace Banderas.Tests.Domain.ValueObjects;

/// <summary>The description rule: optional, at most 500 characters; empty means none.</summary>
[Trait("Category", "Unit")]
public sealed class FlagDescriptionTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Normalize_NullOrEmpty_IsNull(string? cleaned)
    {
        FlagDescription.Normalize(cleaned).ShouldBeNull();
    }

    [Fact]
    public void Normalize_Text_IsUnchanged()
    {
        FlagDescription.Normalize("Toggles the dark theme.").ShouldBe("Toggles the dark theme.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("a")]
    public void IsValid_NoneOrShortText_IsTrue(string? description)
    {
        FlagDescription.IsValid(description).ShouldBeTrue();
    }

    [Fact]
    public void IsValid_At500Chars_IsTrue_At501_IsFalse()
    {
        FlagDescription.IsValid(new string('a', 500)).ShouldBeTrue();
        FlagDescription.IsValid(new string('a', 501)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void IsValid_Blank_IsFalse_BecauseNoneIsNull(string description)
    {
        FlagDescription.IsValid(description).ShouldBeFalse();
    }
}

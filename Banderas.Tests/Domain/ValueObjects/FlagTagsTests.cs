using Banderas.Domain.ValueObjects;
using Shouldly;

namespace Banderas.Tests.Domain.ValueObjects;

/// <summary>The tag rules: normalize (lowercase, dedupe), then at most 20 tags of 1–50 characters.</summary>
[Trait("Category", "Unit")]
public sealed class FlagTagsTests
{
    [Fact]
    public void Normalize_LowercasesAndDropsDuplicates_KeepingFirstOrder()
    {
        IReadOnlyList<string> tags = FlagTags.Normalize(["UI", "theme", "ui", "Theme", "ops"]);

        tags.ShouldBe(["ui", "theme", "ops"]);
    }

    [Fact]
    public void Normalize_Null_IsEmpty()
    {
        FlagTags.Normalize(null).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("checkout")]
    [InlineData("release-q2")]
    [InlineData("team_alpha")]
    [InlineData("a")]
    public void IsValidTag_LowercaseLettersDigitsHyphensUnderscores_IsTrue(string tag)
    {
        FlagTags.IsValidTag(tag).ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("Checkout")]
    [InlineData("space inside")]
    [InlineData("tag.with.dots")]
    [InlineData("tag/slash")]
    [InlineData("abc\n")] // \z, not $: a trailing newline doesn't pass
    public void IsValidTag_OutsideThePattern_IsFalse(string tag)
    {
        FlagTags.IsValidTag(tag).ShouldBeFalse();
    }

    [Fact]
    public void IsValidTag_At50Chars_IsTrue_At51_IsFalse()
    {
        FlagTags.IsValidTag(new string('a', 50)).ShouldBeTrue();
        FlagTags.IsValidTag(new string('a', 51)).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_20DistinctValidTags_IsTrue()
    {
        FlagTags.IsValid([.. Enumerable.Range(1, 20).Select(i => $"tag-{i}")]).ShouldBeTrue();
    }

    [Fact]
    public void IsValid_21Tags_IsFalse()
    {
        FlagTags.IsValid([.. Enumerable.Range(1, 21).Select(i => $"tag-{i}")]).ShouldBeFalse();
    }

    [Fact]
    public void IsValid_Empty_IsTrue()
    {
        FlagTags.IsValid([]).ShouldBeTrue();
    }

    [Theory]
    [InlineData("ui", "ui")] // not deduplicated
    [InlineData("ui", "Theme")] // not lowercased
    [InlineData("ui", "bad tag")]
    public void IsValid_AListThatIsNotNormalizedAndValid_IsFalse(string first, string second)
    {
        FlagTags.IsValid([first, second]).ShouldBeFalse();
    }
}

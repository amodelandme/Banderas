using Banderas.Api.Shared;
using Shouldly;

namespace Banderas.Tests.InputSanitization;

/// <summary>
/// <see cref="InputSanitizer"/> (<c>Banderas.Api/Shared</c>): trims and strips control characters except tab.
/// The folder isn't named <c>Shared</c> because that is a VB keyword (CA1716).
/// </summary>
[Trait("Category", "Unit")]
public sealed class InputSanitizerTests
{
    [Fact]
    public void Clean_Null_IsNull()
    {
        InputSanitizer.Clean(null).ShouldBeNull();
    }

    [Theory]
    [InlineData("  padded  ", "padded")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("plain", "plain")]
    public void Clean_TrimsWhitespace(string input, string expected)
    {
        InputSanitizer.Clean(input).ShouldBe(expected);
    }

    [Theory]
    [InlineData("a\u0000b", "ab")]
    [InlineData("a\nb\rc", "abc")]
    [InlineData("a\u001Fb", "ab")]
    [InlineData("\u0007bell", "bell")]
    public void Clean_RemovesControlCharacters(string input, string expected)
    {
        InputSanitizer.Clean(input).ShouldBe(expected);
    }

    [Fact]
    public void Clean_KeepsAnInnerTab_AndPrintableAndNonAsciiText()
    {
        InputSanitizer.Clean("a\tb Ünïcødé ✓").ShouldBe("a\tb Ünïcødé ✓");
    }

    [Fact]
    public void Clean_TrimsATabAtTheEnds()
    {
        InputSanitizer.Clean("\tx\t").ShouldBe("x");
    }

    [Fact]
    public void CleanCollection_Null_IsEmpty()
    {
        InputSanitizer.CleanCollection(null).ShouldBeEmpty();
    }

    [Fact]
    public void CleanCollection_CleansEachEntry_DropsEmptyOnes_AndKeepsOrderAndDuplicates()
    {
        InputSanitizer.CleanCollection([" b ", "", "  ", "\n", "a", "b"]).ShouldBe(["b", "a", "b"]);
    }
}

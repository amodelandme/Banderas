using Banderas.Application.Validators;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;
using Shouldly;

namespace Banderas.Tests.Validators;

[Trait("Category", "Unit")]
public sealed class NoneConfigValidatorTests
{
    private readonly NoneConfigValidator _validator = new();

    [Fact]
    [Trait("Category", "Unit")]
    public void StrategyType_ReturnsNone()
    {
        _validator.StrategyType.ShouldBe(RolloutStrategy.None);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Validate_WithNull_ReturnsEmptyJsonConfig()
    {
        // Arrange & Act
        StrategyConfig config = _validator.Validate(null);

        // Assert
        config.ValidatedFor.ShouldBe(RolloutStrategy.None);
        config.RawJson.ShouldBe("{}");
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Validate_WithEmptyString_ReturnsEmptyJsonConfig()
    {
        // Arrange & Act
        StrategyConfig config = _validator.Validate("");

        // Assert
        config.ValidatedFor.ShouldBe(RolloutStrategy.None);
        config.RawJson.ShouldBe("{}");
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Validate_WithWhitespace_ReturnsEmptyJsonConfig()
    {
        StrategyConfig config = _validator.Validate("   ");

        config.ValidatedFor.ShouldBe(RolloutStrategy.None);
        config.RawJson.ShouldBe("{}");
    }

    [Theory]
    [InlineData("""{"percentage":50}""")]
    [InlineData("""{"roles":["Admin"]}""")]
    [InlineData("some-value")]
    [Trait("Category", "Unit")]
    public void Validate_WithNonEmptyConfig_ThrowsBanderasValidationException(string rawJson)
    {
        Action act = () => _validator.Validate(rawJson);

        Should.Throw<BanderasValidationException>(act);
    }
}

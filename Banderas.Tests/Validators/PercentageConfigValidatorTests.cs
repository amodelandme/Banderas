using Banderas.Application.Validators;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;
using Shouldly;

namespace Banderas.Tests.Validators;

[Trait("Category", "Unit")]
public sealed class PercentageConfigValidatorTests
{
    private readonly PercentageConfigValidator _validator = new();

    [Fact]
    [Trait("Category", "Unit")]
    public void StrategyType_ReturnsPercentage()
    {
        _validator.StrategyType.ShouldBe(RolloutStrategy.Percentage);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Validate_WithValidConfig_ReturnsStrategyConfig()
    {
        // Arrange & Act
        StrategyConfig config = _validator.Validate("""{"percentage":50}""");

        // Assert
        config.ValidatedFor.ShouldBe(RolloutStrategy.Percentage);
        config.RawJson.ShouldBe("""{"percentage":50}""");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [Trait("Category", "Unit")]
    public void Validate_WithNullOrEmptyConfig_ThrowsBanderasValidationException(string? rawJson)
    {
        // Arrange & Act
        Action act = () => _validator.Validate(rawJson);

        // Assert
        Should.Throw<BanderasValidationException>(act);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Validate_WithNonJsonConfig_ThrowsBanderasValidationException()
    {
        // Arrange & Act
        Action act = () => _validator.Validate("not-json");

        // Assert
        Should.Throw<BanderasValidationException>(act);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Validate_WithMissingPercentageField_ThrowsBanderasValidationException()
    {
        // Arrange & Act
        Action act = () => _validator.Validate("""{"rollout":50}""");

        // Assert
        Should.Throw<BanderasValidationException>(act);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    [Trait("Category", "Unit")]
    public void Validate_WithPercentageOutOfRange_ThrowsBanderasValidationException(int percentage)
    {
        // Arrange & Act
        Action act = () => _validator.Validate($$$"""{"percentage":{{{percentage}}}}""");

        // Assert
        Should.Throw<BanderasValidationException>(act);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    [Trait("Category", "Unit")]
    public void Validate_WithPercentageAtBoundary_ReturnsStrategyConfig(int percentage)
    {
        // Arrange & Act
        StrategyConfig config = _validator.Validate($$$"""{"percentage":{{{percentage}}}}""");

        // Assert
        config.ValidatedFor.ShouldBe(RolloutStrategy.Percentage);
    }
}

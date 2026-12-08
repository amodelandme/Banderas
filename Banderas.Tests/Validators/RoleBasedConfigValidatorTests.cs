using Banderas.Application.Validators;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;
using Shouldly;

namespace Banderas.Tests.Validators;

[Trait("Category", "Unit")]
public sealed class RoleBasedConfigValidatorTests
{
    private readonly RoleBasedConfigValidator _validator = new();

    [Fact]
    [Trait("Category", "Unit")]
    public void StrategyType_ReturnsRoleBased()
    {
        _validator.StrategyType.ShouldBe(RolloutStrategy.RoleBased);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Validate_WithValidConfig_ReturnsStrategyConfig()
    {
        // Arrange & Act
        StrategyConfig config = _validator.Validate("""{"roles":["Admin","Editor"]}""");

        // Assert
        config.ValidatedFor.ShouldBe(RolloutStrategy.RoleBased);
        config.RawJson.ShouldBe("""{"roles":["Admin","Editor"]}""");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [Trait("Category", "Unit")]
    public void Validate_WithNullOrEmptyConfig_ThrowsBanderasValidationException(string? rawJson)
    {
        Action act = () => _validator.Validate(rawJson);

        Should.Throw<BanderasValidationException>(act);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Validate_WithNonJsonConfig_ThrowsBanderasValidationException()
    {
        Action act = () => _validator.Validate("not-json");

        Should.Throw<BanderasValidationException>(act);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Validate_WithMissingRolesField_ThrowsBanderasValidationException()
    {
        Action act = () => _validator.Validate("""{"percentage":50}""");

        Should.Throw<BanderasValidationException>(act);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Validate_WithEmptyRolesArray_ThrowsBanderasValidationException()
    {
        Action act = () => _validator.Validate("""{"roles":[]}""");

        Should.Throw<BanderasValidationException>(act);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Validate_WithRolesNotArray_ThrowsBanderasValidationException()
    {
        Action act = () => _validator.Validate("""{"roles":"Admin"}""");

        Should.Throw<BanderasValidationException>(act);
    }
}

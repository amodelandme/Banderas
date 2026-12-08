using Banderas.Application.Validators;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;
using Shouldly;

namespace Banderas.Tests.Validators;

[Trait("Category", "Unit")]
public sealed class StrategyConfigFactoryTests
{
    private readonly StrategyConfigFactory _factory = new([
        new NoneConfigValidator(),
        new PercentageConfigValidator(),
        new RoleBasedConfigValidator(),
    ]);

    [Fact]
    [Trait("Category", "Unit")]
    public void Create_Percentage_WithValidConfig_ReturnsStrategyConfig()
    {
        StrategyConfig config = _factory.Create(
            RolloutStrategy.Percentage,
            """{"percentage":50}"""
        );

        config.ValidatedFor.ShouldBe(RolloutStrategy.Percentage);
        config.RawJson.ShouldBe("""{"percentage":50}""");
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Create_RoleBased_WithValidConfig_ReturnsStrategyConfig()
    {
        StrategyConfig config = _factory.Create(
            RolloutStrategy.RoleBased,
            """{"roles":["Admin"]}"""
        );

        config.ValidatedFor.ShouldBe(RolloutStrategy.RoleBased);
        config.RawJson.ShouldBe("""{"roles":["Admin"]}""");
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Create_None_WithNullConfig_ReturnsEmptyJsonConfig()
    {
        StrategyConfig config = _factory.Create(RolloutStrategy.None, null);

        config.ValidatedFor.ShouldBe(RolloutStrategy.None);
        config.RawJson.ShouldBe("{}");
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Create_Percentage_WithRolesConfig_ThrowsBanderasValidationException()
    {
        Action act = () => _factory.Create(RolloutStrategy.Percentage, """{"roles":["Admin"]}""");

        Should.Throw<BanderasValidationException>(act);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Create_RoleBased_WithPercentageConfig_ThrowsBanderasValidationException()
    {
        Action act = () => _factory.Create(RolloutStrategy.RoleBased, """{"percentage":50}""");

        Should.Throw<BanderasValidationException>(act);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Create_None_WithNonEmptyConfig_ThrowsBanderasValidationException()
    {
        Action act = () => _factory.Create(RolloutStrategy.None, """{"percentage":50}""");

        Should.Throw<BanderasValidationException>(act);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Create_UnregisteredStrategy_ThrowsInvalidOperationException()
    {
        // A factory with no validators registered
        var emptyFactory = new StrategyConfigFactory([]);

        Action act = () => emptyFactory.Create(RolloutStrategy.Percentage, """{"percentage":50}""");

        Should.Throw<InvalidOperationException>(act);
    }
}

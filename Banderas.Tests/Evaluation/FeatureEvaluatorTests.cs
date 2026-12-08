using Banderas.Application.Evaluation;
using Banderas.Application.Strategies;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Interfaces;
using Banderas.Domain.ValueObjects;
using Banderas.Tests.Helpers;
using Shouldly;

namespace Banderas.Tests.Evaluation;

[Trait("Category", "Unit")]
public sealed class FeatureEvaluatorTests
{
    [Fact]
    [Trait("Category", "Unit")]
    public void Evaluate_WhenStrategyIsNone_ReturnsTrue()
    {
        // Arrange
        var evaluator = new FeatureEvaluator(
            new IRolloutStrategy[]
            {
                new NoneStrategy(),
                new PercentageStrategy(),
                new RoleStrategy(),
            }
        );
        Flag flag = FlagBuilder.Build(strategy: RolloutStrategy.None, strategyConfig: null);
        var context = new FeatureEvaluationContext("user-1", [], EnvironmentType.Development);

        // Act
        bool result = evaluator.Evaluate(flag, context);

        // Assert
        result.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Evaluate_WhenStrategyIsPercentage_DelegatesToPercentageStrategy()
    {
        // Arrange
        // Percentage set to 100 guarantees true for any userId without needing
        // to know the specific bucket.
        var evaluator = new FeatureEvaluator(
            new IRolloutStrategy[]
            {
                new NoneStrategy(),
                new PercentageStrategy(),
                new RoleStrategy(),
            }
        );
        Flag flag = FlagBuilder.Build(
            strategy: RolloutStrategy.Percentage,
            strategyConfig: """{"percentage": 100}"""
        );
        var context = new FeatureEvaluationContext("user-1", [], EnvironmentType.Development);

        // Act
        bool result = evaluator.Evaluate(flag, context);

        // Assert
        result.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Evaluate_WhenStrategyIsRoleBased_DelegatesToRoleStrategy()
    {
        // Arrange
        var evaluator = new FeatureEvaluator(
            new IRolloutStrategy[]
            {
                new NoneStrategy(),
                new PercentageStrategy(),
                new RoleStrategy(),
            }
        );
        Flag flag = FlagBuilder.Build(
            strategy: RolloutStrategy.RoleBased,
            strategyConfig: """{"roles": ["Admin"]}"""
        );
        var context = new FeatureEvaluationContext(
            "user-1",
            ["Admin"],
            EnvironmentType.Development
        );

        // Act
        bool result = evaluator.Evaluate(flag, context);

        // Assert
        result.ShouldBeTrue();
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Evaluate_WhenStrategyNotRegistered_ReturnsFalse()
    {
        // Arrange
        // Only NoneStrategy is registered; a Percentage flag is not in the registry.
        // An unknown strategy type must never accidentally grant access — fail-closed contract.
        var evaluator = new FeatureEvaluator(new IRolloutStrategy[] { new NoneStrategy() });
        Flag flag = FlagBuilder.Build(
            strategy: RolloutStrategy.Percentage,
            strategyConfig: """{"percentage": 100}"""
        );
        var context = new FeatureEvaluationContext("user-1", [], EnvironmentType.Development);

        // Act
        bool result = evaluator.Evaluate(flag, context);

        // Assert
        result.ShouldBeFalse();
    }
}

using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.ValueObjects;
using Banderas.Tests.Helpers;
using Shouldly;

namespace Banderas.Tests.Domain;

[Trait("Category", "Unit")]
public sealed class FlagConstructorMetadataTests
{
    [Fact]
    [Trait("Category", "Unit")]
    public void Ctor_WhenDescriptionAndTagsOmitted_DefaultsToNullAndEmpty()
    {
        Flag flag = FlagBuilder.Build();

        flag.Description.ShouldBeNull();
        flag.Tags.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void Ctor_WhenDescriptionAndTagsProvided_PersistsBoth()
    {
        var config = new StrategyConfig(RolloutStrategy.None, "{}");

        var flag = new Flag(
            name: "checkout-v2",
            environment: EnvironmentType.Development,
            isEnabled: true,
            strategyType: RolloutStrategy.None,
            strategyConfig: config,
            variations: FlagBuilder.DefaultVariations(),
            description: "Controls the v2 checkout flow",
            tags: ["squad-checkout", "release-q2"]
        );

        flag.Description.ShouldBe("Controls the v2 checkout flow");
        flag.Tags.ShouldBe(["squad-checkout", "release-q2"], ignoreOrder: true);
    }
}

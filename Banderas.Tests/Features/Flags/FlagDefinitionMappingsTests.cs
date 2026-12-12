using Banderas.Api.Features.Flags;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.Features.Flags;

/// <summary>A Flag's response lists its config in every Environment, through <c>FlagDefinition.GetConfig</c> (#118).</summary>
[Trait("Category", "Unit")]
public sealed class FlagDefinitionMappingsTests
{
    private static readonly Project Project = new("shop", "Shop");
    private static readonly Environment Development = new(Project, "development", "Dev", false);
    private static readonly Environment Production = new(Project, "production", "Prod", true);

    private static FlagDefinition NewFlag(params Environment[] environments) =>
        new(
            Project,
            "dark-mode",
            "Dark mode",
            [new("off", VariationKind.Boolean, "false"), new("on", VariationKind.Boolean, "true")],
            environments
        );

    [Fact]
    public void ToResponse_ListsTheConfigInEveryEnvironment_InEnvironmentOrder()
    {
        FlagDefinitionResponse response = FlagDefinitionMappings.ToResponse(
            NewFlag(Development, Production),
            [Production, Development]
        );

        response.Environments.Select(e => e.Environment).ShouldBe(["production", "development"]);
    }

    [Fact]
    public void ToResponse_WhenTheFlagHasNoConfigInAnEnvironment_ThrowsInsteadOfLeavingItOut()
    {
        Should.Throw<InvalidOperationException>(() =>
            FlagDefinitionMappings.ToResponse(NewFlag(Development), [Development, Production])
        );
    }
}

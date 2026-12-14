using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.Domain;

/// <summary>
/// The one lookup for "this Flag's config in that Environment" (#118): <c>FindConfig</c> answers null for a
/// missing config, and <c>GetConfig</c> treats one as a broken invariant.
/// </summary>
[Trait("Category", "Unit")]
public sealed class FlagDefinitionConfigLookupTests
{
    private static readonly Project Project = new("web-app", "Web App");

    private static readonly Environment Staging = new(
        Project,
        "staging",
        "Staging",
        isProduction: false
    );

    // In the Project, but the Flag below was created without it: the corrupted-data case.
    private static readonly Environment Production = new(
        Project,
        "production",
        "Production",
        isProduction: true
    );

    private static FlagDefinition Create() =>
        new(
            Project,
            "checkout.new-header",
            "New header",
            [new("off", VariationKind.Boolean, "false"), new("on", VariationKind.Boolean, "true")],
            [Staging]
        );

    [Fact]
    public void FindConfig_ReturnsTheConfigInTheEnvironment()
    {
        FlagDefinition flag = Create();

        EnvironmentConfig config = flag.FindConfig(Staging).ShouldNotBeNull();

        config.EnvironmentId.ShouldBe(Staging.Id);
    }

    [Fact]
    public void FindConfig_WhenTheFlagHasNoConfigThere_ReturnsNull()
    {
        Create().FindConfig(Production).ShouldBeNull();
    }

    [Fact]
    public void GetConfig_ReturnsTheSameConfigAsFindConfig()
    {
        FlagDefinition flag = Create();

        flag.GetConfig(Staging).ShouldBeSameAs(flag.FindConfig(Staging));
    }

    [Fact]
    public void GetConfig_WhenTheFlagHasNoConfigThere_ThrowsABrokenInvariant()
    {
        InvalidOperationException thrown = Should.Throw<InvalidOperationException>(() =>
            Create().GetConfig(Production)
        );

        thrown.Message.ShouldContain("checkout.new-header", Case.Sensitive);
        thrown.Message.ShouldContain("production", Case.Sensitive);
    }

    [Fact]
    public void Configure_WhenTheFlagHasNoConfigThere_ThrowsABrokenInvariant()
    {
        Should.Throw<InvalidOperationException>(() =>
            Create()
                .Configure(
                    Production,
                    true,
                    "off",
                    """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}"""
                )
        );
    }
}

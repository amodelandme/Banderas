using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Ports;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.InputSanitization;

/// <summary>
/// <see cref="EngineVariationReader"/> (<c>Banderas.Api/Shared</c>): the engine answers the Domain's
/// "which Variations does this rollout serve" (#118). The folder isn't named <c>Shared</c> (CA1716).
/// </summary>
[Trait("Category", "Unit")]
public sealed class EngineVariationReaderTests
{
    [Fact]
    public void ServedBy_NamesEachFieldAsTheConfigApiDoes()
    {
        IReadOnlyList<VariationReference> served = EngineVariationReader.Instance.ServedBy(
            """{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["beta"]}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}"""
        );

        served.ShouldBe([
            new VariationReference("rollout.rules[0].serve.variation", "on"),
            new VariationReference("rollout.fallthrough.variation", "off"),
        ]);
    }

    [Theory]
    [InlineData("""{"type":"gradual","variation":"on"}""")]
    [InlineData("""{"type":"everyone","variation":"on"}""")] // removed by #160
    [InlineData("not json")]
    public void ServedBy_WhenTheStoredRolloutDoesNotParse_ThrowsABrokenInvariant(string rollout)
    {
        Should.Throw<InvalidOperationException>(() =>
            EngineVariationReader.Instance.ServedBy(rollout)
        );
    }

    [Fact]
    public void UpdateDefinition_WhenAStoredRolloutDoesNotParse_ThrowsABrokenInvariant()
    {
        // Only a manual database edit (or an unmigrated engine change) gets here: Configure takes any
        // non-blank rollout, because the configure operation validates it first.
        Project project = new("web-app", "Web App");
        Environment staging = new(project, "staging", "Staging", isProduction: false);
        IReadOnlyList<Banderas.Domain.ValueObjects.Variation> menu =
        [
            new("off", VariationKind.Boolean, "false"),
            new("on", VariationKind.Boolean, "true"),
        ];
        FlagDefinition flag = new(project, "dark-mode", "Dark mode", menu, [staging]);
        flag.Configure(staging, false, "off", """{"type":"gradual"}""");

        Should.Throw<InvalidOperationException>(() =>
            flag.UpdateDefinition(
                "Renamed",
                null,
                [],
                menu,
                [staging],
                EngineVariationReader.Instance
            )
        );
        flag.Name.ShouldBe("Dark mode");
    }
}

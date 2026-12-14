using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.ValueObjects;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.Domain;

/// <summary>
/// Which Variations a new menu changes that given Environments' configs use (#148): the input to the production
/// rule for definition updates. Removed keys are the Variation-in-use rule's, not this one's.
/// </summary>
[Trait("Category", "Unit")]
public sealed class FlagDefinitionChangedVariationsTests
{
    private static readonly Project Project = new("web-app", "Web App");

    private static readonly Environment Staging = new(
        Project,
        "staging",
        "Staging",
        isProduction: false
    );

    private static readonly Environment Production = new(
        Project,
        "production",
        "Production",
        isProduction: true
    );

    private static readonly IReadOnlyList<Variation> Limits =
    [
        new("low", VariationKind.Number, "10"),
        new("high", VariationKind.Number, "100"),
        new("none", VariationKind.Number, "0"),
    ];

    private static FlagDefinition Create() =>
        new(Project, "checkout.limit", "Limit", Limits, [Staging, Production]);

    private static IReadOnlyList<VariationUsage> ChangedIn(
        FlagDefinition flag,
        IReadOnlyList<Variation> menu,
        params Environment[] environments
    ) => flag.ChangedVariationsUsedIn(menu, environments, EngineVariationReader.Instance);

    private static IReadOnlyList<Variation> With(string key, string value) =>
        [.. Limits.Select(v => v.Key == key ? new Variation(key, v.Kind, value) : v)];

    [Fact]
    public void ChangingAValueAnOnConfigServes_ListsItsUses()
    {
        FlagDefinition flag = Create();
        flag.Configure(
            Production,
            true,
            "low",
            """{"type":"rules","rules":[],"fallthrough":{"variation":"high"}}"""
        );

        IReadOnlyList<VariationUsage> changed = ChangedIn(flag, With("high", "0"), Production);

        changed.ShouldBe([
            new VariationUsage("production", "rollout.fallthrough.variation", "high"),
        ]);
    }

    [Fact]
    public void ChangingTheOffVariationOfAnOffConfig_ListsIt()
    {
        // An off config still serves its Off Variation, so its value is as live as an on config's.
        FlagDefinition flag = Create();
        flag.Configure(
            Production,
            false,
            "none",
            """{"type":"rules","rules":[],"fallthrough":{"variation":"high"}}"""
        );

        IReadOnlyList<VariationUsage> changed = ChangedIn(flag, With("none", "5"), Production);

        changed.ShouldBe([new VariationUsage("production", "offVariation", "none")]);
    }

    [Fact]
    public void OnlyTheEnvironmentsGiven_Count()
    {
        // New configs use "low" (the first Variation) as Off Variation and in their rollout's Fallthrough.
        FlagDefinition flag = Create();

        ChangedIn(flag, With("low", "11"), Production)
            .ShouldBe([
                new VariationUsage("production", "offVariation", "low"),
                new VariationUsage("production", "rollout.fallthrough.variation", "low"),
            ]);
        ChangedIn(flag, With("low", "11")).ShouldBeEmpty();
    }

    [Fact]
    public void UsesAreOrderedByTheEnvironmentsGiven()
    {
        FlagDefinition flag = Create();

        ChangedIn(flag, With("low", "11"), Production, Staging)
            .Select(use => use.Environment)
            .ShouldBe(["production", "production", "staging", "staging"]);
    }

    [Fact]
    public void ChangingAVariationNoGivenConfigUses_ListsNothing()
    {
        FlagDefinition flag = Create();
        flag.Configure(
            Staging,
            true,
            "low",
            """{"type":"rules","rules":[],"fallthrough":{"variation":"high"}}"""
        );

        ChangedIn(flag, With("high", "1000"), Production).ShouldBeEmpty();
    }

    [Fact]
    public void AnUnchangedMenu_OrAddedVariations_ListNothing()
    {
        FlagDefinition flag = Create();

        ChangedIn(flag, Limits, Production).ShouldBeEmpty();
        ChangedIn(flag, [.. Limits, new("max", VariationKind.Number, "1000")], Production)
            .ShouldBeEmpty();
    }

    [Fact]
    public void RemovingAUsedVariation_IsNotListed()
    {
        // Removal is VariationInUseException's (409), checked by UpdateDefinition.
        FlagDefinition flag = Create();

        ChangedIn(flag, [Limits[1], Limits[2]], Production).ShouldBeEmpty();
    }

    [Fact]
    public void ReformattingAJsonValue_CountsAsAChange()
    {
        // Values compare exactly, as Variation's own equality does: a security check fails safe.
        IReadOnlyList<Variation> menu = [new("cfg", VariationKind.Json, """{"a":1}""")];
        FlagDefinition flag = new(Project, "checkout.cfg", "Config", menu, [Production]);

        ChangedIn(flag, [new("cfg", VariationKind.Json, """{ "a": 1 }""")], Production)
            .ShouldBe([
                new VariationUsage("production", "offVariation", "cfg"),
                new VariationUsage("production", "rollout.fallthrough.variation", "cfg"),
            ]);
    }

    [Fact]
    public void ChangingTheKind_CountsAsAChange()
    {
        IReadOnlyList<Variation> menu =
        [
            new("off", VariationKind.Boolean, "false"),
            new("on", VariationKind.Boolean, "true"),
        ];
        FlagDefinition flag = new(Project, "checkout.header", "Header", menu, [Production]);

        ChangedIn(
                flag,
                [
                    new("off", VariationKind.String, "\"false\""),
                    new("on", VariationKind.String, "\"true\""),
                ],
                Production
            )
            .Select(use => use.Variation)
            .ShouldBe(["off", "off"]);
    }
}

using System.Reflection;
using System.Text.Json.Serialization;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.Ports;
using Banderas.Domain.ValueObjects;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;
using Rollout = Banderas.Evaluation.Rollout;

namespace Banderas.Tests.Domain;

/// <summary>Updating a flag definition: rename, metadata, and the Variation-in-use and kind-change rules (#90).</summary>
[Trait("Category", "Unit")]
public sealed class FlagDefinitionUpdateTests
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

    private static readonly IReadOnlyList<Environment> Environments = [Staging, Production];

    private static readonly IReadOnlyList<Variation> OnOff =
    [
        new("off", VariationKind.Boolean, "false"),
        new("on", VariationKind.Boolean, "true"),
    ];

    private static FlagDefinition Create(IReadOnlyList<Variation>? variations = null) =>
        new(Project, "checkout.new-header", "New header", variations ?? OnOff, Environments);

    private static void Update(
        FlagDefinition flag,
        IReadOnlyList<Variation>? variations = null,
        string? name = null,
        string? description = null,
        IReadOnlyList<string>? tags = null
    ) =>
        flag.UpdateDefinition(
            name ?? flag.Name,
            description,
            tags ?? [],
            variations ?? flag.Variations,
            Environments,
            EngineVariationReader.Instance
        );

    // ---------------------------------------------------------------- Rename and metadata

    [Fact]
    public void Update_Rename_KeepsTheKeyAndSalt()
    {
        FlagDefinition flag = Create();
        string salt = flag.Salt;

        Update(flag, name: "Shiny header");

        flag.Name.ShouldBe("Shiny header");
        flag.Key.ShouldBe("checkout.new-header");
        flag.Salt.ShouldBe(salt);
    }

    [Fact]
    public void Update_ReplacesDescriptionTagsAndVariations_AndBumpsUpdatedAt()
    {
        FlagDefinition flag = Create();
        DateTime before = flag.UpdatedAt;
        IReadOnlyList<Variation> menu =
        [
            new("off", VariationKind.Boolean, "false"),
            new("on", VariationKind.Boolean, "true"),
        ];

        Update(flag, menu, description: "Header test", tags: ["checkout"]);

        flag.Description.ShouldBe("Header test");
        flag.Tags.ShouldBe(["checkout"]);
        flag.Variations.ShouldBe(menu);
        flag.UpdatedAt.ShouldBeGreaterThanOrEqualTo(before);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Update_RejectsABlankName(string name)
    {
        FlagDefinition flag = Create();

        Should.Throw<BanderasValidationException>(() => Update(flag, name: name));
    }

    [Fact]
    public void Update_RejectsA501CharacterDescription()
    {
        FlagDefinition flag = Create();

        Should.Throw<BanderasValidationException>(() =>
            Update(flag, description: new string('d', 501))
        );
    }

    [Fact]
    public void Update_Rejects21Tags_AndLeavesTheDefinitionUnchanged()
    {
        FlagDefinition flag = Create();

        Should.Throw<BanderasValidationException>(() =>
            Update(
                flag,
                name: "Renamed",
                tags: [.. Enumerable.Range(1, 21).Select(i => $"tag-{i}")]
            )
        );

        flag.Name.ShouldBe("New header");
        flag.Tags.ShouldBeEmpty();
    }

    [Fact]
    public void Update_RejectsATagThatIsNotNormalized()
    {
        FlagDefinition flag = Create();

        Should.Throw<BanderasValidationException>(() => Update(flag, tags: ["UI"]));
    }

    [Fact]
    public void Update_RejectsAnInvalidMenu()
    {
        FlagDefinition flag = Create();

        Should.Throw<FlagDomainException>(() => Update(flag, variations: []));
    }

    [Fact]
    public void Update_RejectedMenu_LeavesTheDefinitionUnchanged()
    {
        FlagDefinition flag = Create();
        IReadOnlyList<Variation> before = flag.Variations;
        DateTime updatedAt = flag.UpdatedAt;

        Should.Throw<FlagDomainException>(() =>
            Update(
                flag,
                name: "Renamed",
                variations:
                [
                    new("off", VariationKind.Boolean, "false"),
                    new("one", VariationKind.Number, "1"),
                ]
            )
        );

        flag.Variations.ShouldBe(before);
        flag.Name.ShouldNotBe("Renamed");
        flag.UpdatedAt.ShouldBe(updatedAt);
    }

    [Fact]
    public void Update_RejectsAnArchivedFlag()
    {
        FlagDefinition flag = Create();
        flag.Archive();

        FlagDomainException thrown = Should.Throw<FlagDomainException>(() =>
            Update(flag, name: "Renamed")
        );
        thrown.Message.ShouldContain("archived", Case.Sensitive);
        flag.Name.ShouldBe("New header");
    }

    // ---------------------------------------------------------------- Variation in use

    [Fact]
    public void Update_RemovingTheDefaultOffVariation_ListsEveryEnvironmentThatUsesIt()
    {
        FlagDefinition flag = Create();

        VariationInUseException thrown = Should.Throw<VariationInUseException>(() =>
            Update(flag, [new("on", VariationKind.Boolean, "true")])
        );

        // New configs use "off" as both the Off Variation and the Variation the rollout's Fallthrough serves.
        thrown.Usages.ShouldBe([
            new VariationUsage("staging", "offVariation", "off"),
            new VariationUsage("staging", "rollout.fallthrough.variation", "off"),
            new VariationUsage("production", "offVariation", "off"),
            new VariationUsage("production", "rollout.fallthrough.variation", "off"),
        ]);
        thrown.StatusCode.ShouldBe(409);
        thrown.Message.ShouldContain("'off'", Case.Sensitive);
        flag.Variations.ShouldBe(OnOff);
    }

    [Fact]
    public void Update_RemovingAVariationOnlyASplitServes_IsRejected()
    {
        FlagDefinition flag = Create([
            new("off", VariationKind.String, "\"off\""),
            new("on", VariationKind.String, "\"on\""),
            new("maybe", VariationKind.String, "\"maybe\""),
        ]);
        flag.Configure(
            Staging,
            isOn: true,
            offVariation: "on",
            """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"on","weight":10},{"variation":"maybe","weight":90}]}}"""
        );
        flag.Configure(
            Production,
            false,
            "on",
            """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}"""
        );

        VariationInUseException thrown = Should.Throw<VariationInUseException>(() =>
            Update(flag, [new("on", VariationKind.String, "\"on\"")])
        );

        thrown.Usages.ShouldBe([
            new VariationUsage("staging", "rollout.fallthrough.split[1].variation", "maybe"),
        ]);
    }

    /// <summary>
    /// Rollouts keyed by their <c>type</c> discriminator, each serving <c>c</c> in the field named: a Rule's
    /// Variation, the Fallthrough's Variation, and a Split in either. Every rollout type must have a row: see <see cref="EveryRolloutType_HasARowInTheInUseTheory"/>.
    /// </summary>
    public static TheoryData<string, string, string> RolloutServingC() =>
        new()
        {
            {
                "rules",
                """{"type":"rules","rules":[{"conditions":[{"attribute":"userId","operator":"in","values":["u-1"]}],"serve":{"variation":"a"}},{"conditions":[{"attribute":"roles","operator":"in","values":["beta"]}],"serve":{"variation":"c"}}],"fallthrough":{"variation":"a"}}""",
                "rollout.rules[1].serve.variation"
            },
            {
                "rules",
                """{"type":"rules","rules":[],"fallthrough":{"variation":"c"}}""",
                "rollout.fallthrough.variation"
            },
            {
                "rules",
                """{"type":"rules","rules":[],"fallthrough":{"split":[{"variation":"a","weight":10},{"variation":"c","weight":90}]}}""",
                "rollout.fallthrough.split[1].variation"
            },
            {
                "rules",
                """{"type":"rules","rules":[{"conditions":[{"attribute":"roles","operator":"in","values":["beta"]}],"serve":{"split":[{"variation":"c","weight":50},{"variation":"a","weight":50}]}}],"fallthrough":{"variation":"a"}}""",
                "rollout.rules[0].serve.split[0].variation"
            },
        };

    [Theory]
    [MemberData(nameof(RolloutServingC))]
    public void Update_RemovingAVariationAnyRolloutTypeServes_IsRejected(
        string type,
        string rollout,
        string field
    )
    {
        FlagDefinition flag = Create(AbcMenu);
        flag.Configure(Staging, isOn: true, offVariation: "a", rollout);

        VariationInUseException thrown = Should.Throw<VariationInUseException>(() =>
            Update(flag, [AbcMenu[0], AbcMenu[1]])
        );

        thrown.Usages.ShouldBe([new VariationUsage("staging", field, "c")], customMessage: type);
        thrown.StatusCode.ShouldBe(409);
        flag.Variations.ShouldBe(AbcMenu);
    }

    [Fact]
    public void EveryRolloutType_HasARowInTheInUseTheory()
    {
        // When a new rollout type is added, this fails until the theory above covers it.
        string[] types =
        [
            .. typeof(Rollout)
                .GetCustomAttributes<JsonDerivedTypeAttribute>()
                .Select(attribute => (string)attribute.TypeDiscriminator!),
        ];
        string[] covered = [.. RolloutServingC().Select(row => (string)row[0]).Distinct()];

        types.ShouldNotBeEmpty();
        covered.ShouldBe(types, ignoreOrder: true);
    }

    [Fact]
    public void Update_VariationsInUse_AreOrderedByEnvironmentThenField()
    {
        // The configs are created production first; the uses still follow the Environment order given.
        FlagDefinition flag = new(
            Project,
            "checkout.new-header",
            "New header",
            AbcMenu,
            [Production, Staging]
        );
        flag.Configure(
            Production,
            false,
            "c",
            """{"type":"rules","rules":[{"conditions":[{"attribute":"userId","operator":"in","values":["u-1"]}],"serve":{"variation":"c"}}],"fallthrough":{"variation":"c"}}"""
        );
        flag.Configure(
            Staging,
            false,
            "a",
            """{"type":"rules","rules":[],"fallthrough":{"variation":"c"}}"""
        );

        VariationInUseException thrown = Should.Throw<VariationInUseException>(() =>
            Update(flag, [AbcMenu[0], AbcMenu[1]])
        );

        thrown.Usages.ShouldBe([
            new VariationUsage("staging", "rollout.fallthrough.variation", "c"),
            new VariationUsage("production", "offVariation", "c"),
            new VariationUsage("production", "rollout.rules[0].serve.variation", "c"),
            new VariationUsage("production", "rollout.fallthrough.variation", "c"),
        ]);
    }

    [Fact]
    public void Update_AsksTheReaderForEachStoredRollout()
    {
        // The Domain doesn't read rollouts itself: a field only the reader knows about still blocks removal.
        FlagDefinition flag = Create(AbcMenu);
        StubReader reader = new(new VariationReference("rollout.splits[1].variation", "c"));

        VariationInUseException thrown = Should.Throw<VariationInUseException>(() =>
            flag.UpdateDefinition(
                flag.Name,
                null,
                [],
                [AbcMenu[0], AbcMenu[1]],
                Environments,
                reader
            )
        );

        thrown.Usages.ShouldBe([
            new VariationUsage("staging", "rollout.splits[1].variation", "c"),
            new VariationUsage("production", "rollout.splits[1].variation", "c"),
        ]);
        reader.Rollouts.ShouldBe([
            """{"type":"rules","rules":[],"fallthrough":{"variation":"a"}}""",
            """{"type":"rules","rules":[],"fallthrough":{"variation":"a"}}""",
        ]);
    }

    private static readonly IReadOnlyList<Variation> AbcMenu =
    [
        new("a", VariationKind.String, "\"a\""),
        new("b", VariationKind.String, "\"b\""),
        new("c", VariationKind.String, "\"c\""),
    ];

    /// <summary>Answers every rollout with the same references, and records what it was asked.</summary>
    private sealed class StubReader(params VariationReference[] references) : IVariationReader
    {
        public List<string> Rollouts { get; } = [];

        public IReadOnlyList<VariationReference> ServedBy(string rollout)
        {
            Rollouts.Add(rollout);
            return references;
        }
    }

    [Fact]
    public void Update_RemovingAVariationNoConfigUses_IsAllowed()
    {
        FlagDefinition flag = Create();

        Update(flag, [new("off", VariationKind.Boolean, "false")]);

        flag.Variations.Select(v => v.Key).ShouldBe(["off"]);
    }

    // ---------------------------------------------------------------- Kind change

    private static readonly IReadOnlyList<Variation> OnOffAsStrings =
    [
        new("off", VariationKind.String, "\"off\""),
        new("on", VariationKind.String, "\"on\""),
    ];

    [Fact]
    public void Update_ChangingTheKind_WhileAConfigIsOn_IsRejected()
    {
        FlagDefinition flag = Create();
        flag.Configure(
            Production,
            true,
            "off",
            """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}"""
        );

        FlagDomainException thrown = Should.Throw<FlagDomainException>(() =>
            Update(flag, OnOffAsStrings)
        );

        thrown.Message.ShouldContain("production", Case.Sensitive);
        flag.Variations.ShouldBe(OnOff);
    }

    [Fact]
    public void Update_ChangingTheKind_WhileEveryConfigIsOff_IsAllowed()
    {
        FlagDefinition flag = Create();

        Update(flag, OnOffAsStrings);

        flag.Variations.ShouldBe(OnOffAsStrings);
    }

    [Fact]
    public void Update_ChangingTheKind_WhileEveryConfigIsOff_StillRejectsARemovedKeyInUse()
    {
        FlagDefinition flag = Create();

        Should.Throw<VariationInUseException>(() =>
            Update(flag, [new("on", VariationKind.String, "\"on\"")])
        );
    }

    [Fact]
    public void Update_KeepingTheKind_WhileAConfigIsOn_IsAllowed()
    {
        FlagDefinition flag = Create();
        flag.Configure(
            Production,
            true,
            "off",
            """{"type":"rules","rules":[],"fallthrough":{"variation":"on"}}"""
        );

        Update(flag, name: "Renamed while on");

        flag.Name.ShouldBe("Renamed while on");
    }
}

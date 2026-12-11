using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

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
            Environments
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

        // New configs use "off" as both the Off Variation and the everyone rollout's Variation.
        thrown.Usages.ShouldBe(
            [
                new VariationUsage("staging", "offVariation", "off"),
                new VariationUsage("staging", "rollout.variation", "off"),
                new VariationUsage("production", "offVariation", "off"),
                new VariationUsage("production", "rollout.variation", "off"),
            ],
            ignoreOrder: true
        );
        thrown.StatusCode.ShouldBe(409);
        thrown.Message.ShouldContain("'off'", Case.Sensitive);
        flag.Variations.ShouldBe(OnOff);
    }

    [Fact]
    public void Update_RemovingTheRolloutsOtherwiseVariation_IsRejected()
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
            """{"type":"percentage","percentage":10,"variation":"on","otherwise":"maybe"}"""
        );
        flag.Configure(Production, false, "on", """{"type":"everyone","variation":"on"}""");

        VariationInUseException thrown = Should.Throw<VariationInUseException>(() =>
            Update(flag, [new("on", VariationKind.String, "\"on\"")])
        );

        thrown.Usages.ShouldBe([new VariationUsage("staging", "rollout.otherwise", "maybe")]);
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
        flag.Configure(Production, true, "off", """{"type":"everyone","variation":"on"}""");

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
        flag.Configure(Production, true, "off", """{"type":"everyone","variation":"on"}""");

        Update(flag, name: "Renamed while on");

        flag.Name.ShouldBe("Renamed while on");
    }
}

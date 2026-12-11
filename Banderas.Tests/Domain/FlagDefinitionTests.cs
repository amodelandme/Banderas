using System.Text.Json;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.Domain;

/// <summary>Flag definition and environment config rules (spec #84, seam 3; ticket #88).</summary>
[Trait("Category", "Unit")]
public sealed class FlagDefinitionTests
{
    private static readonly Project Project = new("web-app", "Web App");

    private static readonly IReadOnlyList<Environment> Environments =
    [
        new(Project, "development", "Development", isProduction: false),
        new(Project, "staging", "Staging", isProduction: false),
        new(Project, "production", "Production", isProduction: true),
    ];

    private static readonly IReadOnlyList<Variation> OnOff =
    [
        new("off", VariationKind.Boolean, "false"),
        new("on", VariationKind.Boolean, "true"),
    ];

    private static FlagDefinition Create(
        string key = "checkout.new-header",
        string name = "New header",
        IReadOnlyList<Variation>? variations = null,
        IReadOnlyList<Environment>? environments = null,
        string? description = null,
        IReadOnlyList<string>? tags = null
    ) =>
        new(
            Project,
            key,
            name,
            variations ?? OnOff,
            environments ?? Environments,
            description,
            tags
        );

    // ---------------------------------------------------------------- Eager configs

    [Fact]
    public void Create_AddsAConfigInEveryEnvironment()
    {
        FlagDefinition flag = Create();

        flag.Configs.Select(c => c.EnvironmentId)
            .ShouldBe(Environments.Select(e => e.Id), ignoreOrder: true);
    }

    [Fact]
    public void Create_ConfigsStartOffAndServeTheFirstVariation()
    {
        FlagDefinition flag = Create(
            variations:
            [
                new("control", VariationKind.String, "\"blue\""),
                new("treatment", VariationKind.String, "\"green\""),
            ]
        );

        foreach (EnvironmentConfig config in flag.Configs)
        {
            config.IsOn.ShouldBeFalse();
            config.OffVariation.ShouldBe("control");
            using JsonDocument rollout = JsonDocument.Parse(config.Rollout);
            rollout.RootElement.GetProperty("type").GetString().ShouldBe("everyone");
            rollout.RootElement.GetProperty("variation").GetString().ShouldBe("control");
            rollout.RootElement.EnumerateObject().Count().ShouldBe(2);
        }
    }

    [Fact]
    public void AddDefaultConfig_ANewEnvironmentGetsAnOffConfigServingTheFirstVariation()
    {
        FlagDefinition flag = Create(environments: []);
        Environment qa = new(Project, "qa", "QA", isProduction: false);

        EnvironmentConfig config = flag.AddDefaultConfig(qa);

        flag.Configs.ShouldBe([config]);
        config.EnvironmentId.ShouldBe(qa.Id);
        config.IsOn.ShouldBeFalse();
        config.OffVariation.ShouldBe("off");
    }

    [Fact]
    public void AddDefaultConfig_RejectsASecondConfigInTheSameEnvironment()
    {
        FlagDefinition flag = Create();

        Should.Throw<FlagDomainException>(() => flag.AddDefaultConfig(Environments[0]));
    }

    [Fact]
    public void AddDefaultConfig_RejectsAnEnvironmentOfAnotherProject()
    {
        FlagDefinition flag = Create();
        Environment elsewhere = new(new Project("other", "Other"), "qa", "QA", false);

        Should.Throw<FlagDomainException>(() => flag.AddDefaultConfig(elsewhere));
    }

    // ---------------------------------------------------------------- Flag Key

    public static TheoryData<string> ValidKeys =>
        [
            "a",
            "0",
            "checkout.new-header",
            "dark_mode",
            "v2.checkout.button-color_test",
            "a" + new string('b', 99), // 100 characters
        ];

    public static TheoryData<string> InvalidKeys =>
        [
            "",
            ".leading-dot",
            "-leading-hyphen",
            "_leading-underscore",
            "Upper",
            "has:colon",
            "has space",
            " padded",
            "a" + new string('b', 100), // 101 characters
        ];

    [Theory]
    [MemberData(nameof(ValidKeys))]
    public void Create_AcceptsAValidKey(string key)
    {
        Create(key: key).Key.ShouldBe(key);
    }

    [Theory]
    [MemberData(nameof(InvalidKeys))]
    public void Create_RejectsAnInvalidKey(string key)
    {
        Should.Throw<BanderasValidationException>(() => Create(key: key));
    }

    // ---------------------------------------------------------------- Flag Name

    [Theory]
    [InlineData("x")]
    [InlineData("New checkout header (Q3)")]
    public void Create_AcceptsAValidName(string name)
    {
        Create(name: name).Name.ShouldBe(name);
    }

    [Fact]
    public void Create_AcceptsA200CharacterName()
    {
        string name = new('n', 200);
        Create(name: name).Name.ShouldBe(name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RejectsABlankName(string name)
    {
        Should.Throw<BanderasValidationException>(() => Create(name: name));
    }

    [Fact]
    public void Create_RejectsA201CharacterName()
    {
        Should.Throw<BanderasValidationException>(() => Create(name: new string('n', 201)));
    }

    [Fact]
    public void Create_TwoFlagsMayShareAName()
    {
        Create(key: "a", name: "Same").Name.ShouldBe(Create(key: "b", name: "Same").Name);
    }

    // ---------------------------------------------------------------- Description and tags

    [Fact]
    public void Create_KeepsAValidDescriptionAndTags()
    {
        FlagDefinition flag = Create(description: "Header test", tags: ["checkout", "ui"]);

        flag.Description.ShouldBe("Header test");
        flag.Tags.ShouldBe(["checkout", "ui"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_RejectsABlankDescription(string description)
    {
        Should.Throw<BanderasValidationException>(() => Create(description: description));
    }

    [Fact]
    public void Create_RejectsA501CharacterDescription()
    {
        Should.Throw<BanderasValidationException>(() => Create(description: new string('d', 501)));
    }

    [Fact]
    public void Create_Rejects21Tags()
    {
        Should.Throw<BanderasValidationException>(() =>
            Create(tags: [.. Enumerable.Range(1, 21).Select(i => $"tag-{i}")])
        );
    }

    [Theory]
    [InlineData("UI")]
    [InlineData("bad tag")]
    public void Create_RejectsATagThatIsNotNormalizedAndValid(string tag)
    {
        Should.Throw<BanderasValidationException>(() => Create(tags: [tag]));
    }

    [Fact]
    public void Create_RejectsDuplicateTags()
    {
        Should.Throw<BanderasValidationException>(() => Create(tags: ["ui", "ui"]));
    }

    // ---------------------------------------------------------------- Variations

    [Fact]
    public void Create_RejectsAnEmptyMenu()
    {
        Should.Throw<FlagDomainException>(() => Create(variations: []));
    }

    [Fact]
    public void Create_RejectsMoreThan20Variations()
    {
        IReadOnlyList<Variation> menu =
        [
            .. Enumerable
                .Range(0, 21)
                .Select(i => new Variation($"v{i}", VariationKind.Number, $"{i}")),
        ];

        Should.Throw<FlagDomainException>(() => Create(variations: menu));
    }

    [Fact]
    public void Create_AcceptsExactly20VariationsInOrder()
    {
        IReadOnlyList<Variation> menu =
        [
            .. Enumerable
                .Range(0, 20)
                .Select(i => new Variation($"v{i}", VariationKind.Number, $"{i}")),
        ];

        Create(variations: menu).Variations.ShouldBe(menu);
    }

    [Fact]
    public void Create_RejectsMixedKinds()
    {
        Should.Throw<FlagDomainException>(() =>
            Create(
                variations:
                [
                    new("off", VariationKind.Boolean, "false"),
                    new("one", VariationKind.Number, "1"),
                ]
            )
        );
    }

    [Fact]
    public void Create_RejectsDuplicateVariationKeys()
    {
        Should.Throw<FlagDomainException>(() =>
            Create(
                variations:
                [
                    new("same", VariationKind.Number, "1"),
                    new("same", VariationKind.Number, "2"),
                ]
            )
        );
    }

    [Fact]
    public void Create_RejectsDuplicateVariationValues()
    {
        Should.Throw<FlagDomainException>(() =>
            Create(
                variations:
                [
                    new("one", VariationKind.Number, "1"),
                    new("uno", VariationKind.Number, "1"),
                ]
            )
        );
    }

    // ---------------------------------------------------------------- Salt

    [Fact]
    public void Create_GeneratesA32CharacterLowercaseHexSalt()
    {
        Create().Salt.ShouldMatch("^[0-9a-f]{32}$");
    }

    [Fact]
    public void Create_GeneratesADifferentSaltForEveryFlag()
    {
        string[] salts = [.. Enumerable.Range(0, 50).Select(_ => Create().Salt)];

        salts.Distinct().Count().ShouldBe(50);
    }

    // ---------------------------------------------------------------- Archive

    [Fact]
    public void Archive_MarksTheFlagArchived()
    {
        FlagDefinition flag = Create();

        flag.Archive();

        flag.IsArchived.ShouldBeTrue();
        flag.ArchivedAt.ShouldNotBeNull();
    }

    [Fact]
    public void Archive_IsTerminal()
    {
        FlagDefinition flag = Create();
        flag.Archive();

        Should.Throw<FlagDomainException>(flag.Archive);
    }

    [Fact]
    public void EnsureNotArchived_PassesALiveFlagAndRejectsAnArchivedOne()
    {
        FlagDefinition flag = Create();
        flag.EnsureNotArchived();

        flag.Archive();

        Should.Throw<FlagDomainException>(flag.EnsureNotArchived);
    }

    [Fact]
    public void AddDefaultConfig_RejectsAnArchivedFlag()
    {
        FlagDefinition flag = Create(environments: []);
        flag.Archive();

        Should.Throw<FlagDomainException>(() => flag.AddDefaultConfig(Environments[0]));
    }

    // ---------------------------------------------------------------- Configure (#89)

    private const string RolloutServingOn = """{"type":"everyone","variation":"on"}""";

    [Fact]
    public void Configure_ReplacesOnOffOffVariationAndRollout()
    {
        FlagDefinition flag = Create();

        flag.Configure(Environments[1], isOn: true, offVariation: "on", RolloutServingOn);

        EnvironmentConfig config = flag.Configs.Single(c => c.EnvironmentId == Environments[1].Id);
        config.IsOn.ShouldBeTrue();
        config.OffVariation.ShouldBe("on");
        config.Rollout.ShouldBe(RolloutServingOn);
    }

    [Fact]
    public void Configure_LeavesEveryOtherEnvironmentUnchanged()
    {
        FlagDefinition flag = Create();

        flag.Configure(Environments[1], isOn: true, offVariation: "on", RolloutServingOn);

        foreach (
            EnvironmentConfig other in flag.Configs.Where(c =>
                c.EnvironmentId != Environments[1].Id
            )
        )
        {
            other.IsOn.ShouldBeFalse();
            other.OffVariation.ShouldBe("off");
            other.Rollout.ShouldBe("""{"type":"everyone","variation":"off"}""");
        }
    }

    [Fact]
    public void Configure_DoesNotChangeTheDefinitionsUpdatedAt()
    {
        FlagDefinition flag = Create();
        DateTime updatedAt = flag.UpdatedAt;

        flag.Configure(Environments[0], isOn: true, offVariation: "off", RolloutServingOn);

        flag.UpdatedAt.ShouldBe(updatedAt);
    }

    [Fact]
    public void Configure_RejectsAnOffVariationThatIsNotInTheMenu()
    {
        FlagDefinition flag = Create();

        BanderasValidationException ex = Should.Throw<BanderasValidationException>(() =>
            flag.Configure(Environments[0], isOn: false, offVariation: "maybe", RolloutServingOn)
        );
        ex.Message.ShouldContain("'maybe'", Case.Sensitive);
    }

    [Fact]
    public void Configure_RejectsAnOffVariationThatDiffersOnlyInCase()
    {
        FlagDefinition flag = Create();

        Should.Throw<BanderasValidationException>(() =>
            flag.Configure(Environments[0], isOn: false, offVariation: "ON", RolloutServingOn)
        );
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Configure_RejectsABlankRollout(string rollout)
    {
        FlagDefinition flag = Create();

        Should.Throw<BanderasValidationException>(() =>
            flag.Configure(Environments[0], isOn: false, offVariation: "off", rollout)
        );
    }

    [Fact]
    public void Configure_RejectsAnEnvironmentWithoutAConfig()
    {
        FlagDefinition flag = Create(environments: [Environments[0]]);

        Should.Throw<FlagDomainException>(() =>
            flag.Configure(Environments[1], isOn: true, offVariation: "on", RolloutServingOn)
        );
    }

    [Fact]
    public void Configure_RejectsAnArchivedFlag()
    {
        FlagDefinition flag = Create();
        flag.Archive();

        Should.Throw<FlagDomainException>(() =>
            flag.Configure(Environments[0], isOn: true, offVariation: "on", RolloutServingOn)
        );
    }
}

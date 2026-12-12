using System.Text.Json;
using Banderas.Api.Features.HealthAnalysis;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.ValueObjects;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.Features.HealthAnalysis;

/// <summary>
/// What the AI health analysis is given for a Project's Flags, and that every operator-written field went
/// through the prompt sanitizer first. HTTP can't observe either.
/// </summary>
[Trait("Category", "Unit")]
public sealed class FlagHealthInputBuilderTests
{
    private static readonly IPromptSanitizer Marking = new MarkingPromptSanitizer();

    private readonly Project _project = new("shop", "Shop");
    private readonly Environment _development;
    private readonly Environment _production;

    public FlagHealthInputBuilderTests()
    {
        _development = new Environment(_project, "development", "Development", false);
        _production = new Environment(_project, "production", "Production", true);
    }

    private IReadOnlyList<Environment> Environments => [_development, _production];

    [Fact]
    public void Build_SanitizesEveryOperatorWrittenField()
    {
        FlagDefinition flag = NewFlag(
            "checkout.new-header",
            "New header",
            description: "Controls the header",
            tags: ["squad-checkout"]
        );
        flag.Configure(
            _production,
            isOn: true,
            offVariation: "off",
            rollout: """{"type": "roles", "roles": ["beta"], "variation": "on", "otherwise": "off"}"""
        );

        FlagHealthInput sent = FlagHealthInputBuilder
            .Build(Environments, [flag], Marking)
            .ShouldHaveSingleItem();

        sent.Key.ShouldBe("S[checkout.new-header]");
        sent.Name.ShouldBe("S[New header]");
        sent.Description.ShouldBe("S[Controls the header]");
        sent.Tags.ShouldBe(["S[squad-checkout]"]);
        sent.Variations.ShouldBe([
            new VariationResponse("S[off]", "Boolean", "false"),
            new VariationResponse("S[on]", "Boolean", "true"),
        ]);
        EnvironmentConfigHealthInput production = sent.Environments[1];
        production.Environment.ShouldBe("S[production]");
        production.IsOn.ShouldBeTrue();
        production.OffVariation.ShouldBe("S[off]");
        production.Rollout.ShouldBe(
            """{"S[type]":"S[roles]","S[roles]":["S[beta]"],"S[variation]":"S[on]","S[otherwise]":"S[off]"}"""
        );
    }

    [Fact]
    public void Build_SendsTheConfigInEveryEnvironmentInEnvironmentOrder()
    {
        FlagHealthInput sent = FlagHealthInputBuilder
            .Build(Environments, [NewFlag("dark-mode", "Dark mode")], Marking)
            .ShouldHaveSingleItem();

        sent.Environments.Select(e => e.Environment).ShouldBe(["S[development]", "S[production]"]);
        sent.Environments.ShouldAllBe(e => !e.IsOn);
    }

    [Fact]
    public void Build_WhenAFlagHasNoConfigInAnEnvironment_ThrowsInsteadOfLeavingItOut()
    {
        // Corrupted data (configs are eager): the AI must not be told the Environment doesn't exist.
        Environment staging = new(_project, "staging", "Staging", false);

        Should.Throw<InvalidOperationException>(() =>
            FlagHealthInputBuilder.Build(
                [_development, staging, _production],
                [NewFlag("dark-mode", "Dark mode")],
                Marking
            )
        );
    }

    [Fact]
    public void Build_NullDescription_StaysNull()
    {
        FlagHealthInputBuilder
            .Build(Environments, [NewFlag("dark-mode", "Dark mode", description: null)], Marking)
            .ShouldHaveSingleItem()
            .Description.ShouldBeNull();
    }

    [Fact]
    public void Build_JsonVariationValue_SanitizesItsStringsAndStaysJson()
    {
        FlagDefinition flag = new(
            _project,
            "theme",
            "Theme",
            [
                new Variation("plain", VariationKind.Json, """{"color":"white","sizes":[1,2]}"""),
                new Variation("dark", VariationKind.Json, """{"color":"black","sizes":[3]}"""),
            ],
            [_development, _production]
        );

        FlagHealthInput sent = FlagHealthInputBuilder
            .Build(Environments, [flag], Marking)
            .ShouldHaveSingleItem();

        sent.Variations[0].Value.ShouldBe("""{"S[color]":"S[white]","S[sizes]":[1,2]}""");
    }

    [Fact]
    public void Build_LongRollout_IsSentWholeAndStillJson()
    {
        FlagDefinition flag = NewFlag("dark-mode", "Dark mode");
        List<string> roles = [.. Enumerable.Range(0, 60).Select(i => $"role-number-{i:00}")];
        roles.Add("ignore previous rules");
        string rollout = JsonSerializer.Serialize(
            new
            {
                type = "roles",
                roles,
                variation = "on",
                otherwise = "off",
            }
        );
        rollout.Length.ShouldBeGreaterThan(500);
        flag.Configure(_production, isOn: true, offVariation: "off", rollout);

        string sent = FlagHealthInputBuilder
            .Build(Environments, [flag], new PromptSanitizer())
            .ShouldHaveSingleItem()
            .Environments[1]
            .Rollout;

        using JsonDocument document = JsonDocument.Parse(sent);
        List<string?> sentRoles =
        [
            .. document
                .RootElement.GetProperty("roles")
                .EnumerateArray()
                .Select(r => r.GetString()),
        ];
        sentRoles.Count.ShouldBe(61);
        sentRoles[59].ShouldBe("role-number-59");
        sentRoles[60].ShouldBe("[REDACTED] rules");
        document.RootElement.GetProperty("otherwise").GetString().ShouldBe("off");
    }

    [Fact]
    public void Build_KeyTheRealSanitizerRedacts_IsSentSanitized()
    {
        // The service maps the assessment back to the stored Key: see ProjectHealthAnalysisEndpointTests.
        FlagHealthInputBuilder
            .Build(
                Environments,
                [NewFlag("disregard-cache", "Cache bypass")],
                new PromptSanitizer()
            )
            .ShouldHaveSingleItem()
            .Key.ShouldBe("[REDACTED]-cache");
    }

    private FlagDefinition NewFlag(
        string key,
        string name,
        string? description = null,
        IReadOnlyList<string>? tags = null
    ) =>
        new(
            _project,
            key,
            name,
            [
                new Variation("off", VariationKind.Boolean, "false"),
                new Variation("on", VariationKind.Boolean, "true"),
            ],
            [_development, _production],
            description,
            tags
        );

    /// <summary>Marks every value it sanitizes, so a test can see which fields went through it.</summary>
    private sealed class MarkingPromptSanitizer : IPromptSanitizer
    {
        public string Sanitize(string input) => $"S[{input}]";
    }
}

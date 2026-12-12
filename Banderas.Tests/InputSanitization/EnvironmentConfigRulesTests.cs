using System.Text.Json;
using Banderas.Api.Shared;
using Banderas.Domain.Entities;
using Banderas.Domain.Enums;
using Banderas.Domain.Exceptions;
using Banderas.Domain.ValueObjects;
using Shouldly;
using Environment = Banderas.Domain.Entities.Environment;

namespace Banderas.Tests.InputSanitization;

/// <summary>
/// <see cref="EnvironmentConfigRules"/> (<c>Banderas.Api/Shared</c>): the one configure operation the HTTP
/// path and the seeder share (#118). The folder isn't named <c>Shared</c> (CA1716).
/// </summary>
[Trait("Category", "Unit")]
public sealed class EnvironmentConfigRulesTests
{
    private const string OnForEveryone = """{"type":"everyone","variation":"on"}""";

    private static readonly Project Project = new("web-app", "Web App");
    private static readonly Environment Staging = new(Project, "staging", "Staging", false);

    private static readonly IReadOnlyList<Variation> OnOff =
    [
        new("off", VariationKind.Boolean, "false"),
        new("on", VariationKind.Boolean, "true"),
    ];

    private static FlagDefinition NewFlag() =>
        new(Project, "dark-mode", "Dark mode", OnOff, [Staging]);

    private static IReadOnlyDictionary<string, string[]> Configure(
        FlagDefinition flag,
        string rollout,
        string offVariation = "off",
        bool isOn = true
    )
    {
        using JsonDocument document = JsonDocument.Parse(rollout);
        return EnvironmentConfigRules.TryConfigure(
            flag,
            Staging,
            isOn,
            offVariation,
            document.RootElement
        );
    }

    private static void ShouldBeUnchanged(FlagDefinition flag)
    {
        EnvironmentConfig config = flag.GetConfig(Staging);
        config.IsOn.ShouldBeFalse();
        config.OffVariation.ShouldBe("off");
        config.Rollout.ShouldBe("""{"type":"everyone","variation":"off"}""");
    }

    // ---------------------------------------------------------------- Success

    [Fact]
    public void TryConfigure_Valid_ConfiguresTheFlagWithTheCanonicalRollout()
    {
        FlagDefinition flag = NewFlag();

        IReadOnlyDictionary<string, string[]> errors = Configure(
            flag,
            """{ "otherwise": "off", "roles": ["beta"], "variation": "on", "type": "roles" }""",
            offVariation: "on"
        );

        errors.ShouldBeEmpty();
        EnvironmentConfig config = flag.GetConfig(Staging);
        config.IsOn.ShouldBeTrue();
        config.OffVariation.ShouldBe("on");
        config.Rollout.ShouldBe(
            """{"type":"roles","roles":["beta"],"variation":"on","otherwise":"off"}"""
        );
    }

    // ---------------------------------------------------------------- Archived

    [Fact]
    public void TryConfigure_ArchivedFlag_ThrowsBeforeAnyOtherCheck()
    {
        FlagDefinition flag = NewFlag();
        flag.Archive();

        Should.Throw<FlagDomainException>(() =>
            Configure(flag, """{"type":"gradual"}""", offVariation: "maybe")
        );
    }

    // ---------------------------------------------------------------- The rollout on its own

    [Theory]
    [InlineData("\"everyone\"", "'rollout' must be a JSON object with a 'type'.")]
    [InlineData("null", "'rollout' must be a JSON object with a 'type'.")]
    [InlineData(
        """{"type":"everyone","variation":"on","otherwise":"off"}""",
        "'otherwise' isn't a field of a 'everyone' rollout."
    )]
    [InlineData(
        """{"type":"percentage","percentage":101,"variation":"on","otherwise":"off"}""",
        "'percentage' must be from 0 to 100, but it is 101."
    )]
    public void TryConfigure_InvalidRollout_ReturnsARolloutError(string rollout, string error)
    {
        FlagDefinition flag = NewFlag();

        IReadOnlyDictionary<string, string[]> errors = Configure(flag, rollout);

        errors.Keys.ShouldBe(["Rollout"]);
        errors["Rollout"].ShouldBe([error]);
        ShouldBeUnchanged(flag);
    }

    [Fact]
    public void TryConfigure_MissingRollout_ReturnsARolloutError()
    {
        IReadOnlyDictionary<string, string[]> errors = EnvironmentConfigRules.TryConfigure(
            NewFlag(),
            Staging,
            true,
            "off",
            default
        );

        errors["Rollout"].ShouldBe(["'rollout' is required: a JSON object with a 'type'."]);
    }

    [Fact]
    public void TryConfigure_RolloutOfExactlyTheMaxLength_IsAccepted()
    {
        string rollout = RolesRolloutOfLength(EnvironmentConfigRules.MaxRolloutLength);

        Configure(NewFlag(), rollout).ShouldBeEmpty();
    }

    [Fact]
    public void TryConfigure_RolloutOverTheMaxLength_IsRejected()
    {
        string rollout = RolesRolloutOfLength(EnvironmentConfigRules.MaxRolloutLength + 1);

        Configure(NewFlag(), rollout)["Rollout"]
            .ShouldBe(["'rollout' must be at most 2000 characters of JSON."]);
    }

    [Fact]
    public void TryConfigure_UnknownFields_AreEachNamedOnce()
    {
        IReadOnlyDictionary<string, string[]> errors = Configure(
            NewFlag(),
            """{"type":"everyone","variation":"on","weight":1,"otherwise":"off"}"""
        );

        errors["Rollout"]
            .ShouldBe([
                "'weight' isn't a field of a 'everyone' rollout.",
                "'otherwise' isn't a field of a 'everyone' rollout.",
            ]);
    }

    [Fact]
    public void TryConfigure_InvalidRolloutAndOffVariationNotInTheMenu_ReportsOnlyTheRollout()
    {
        // A rollout that isn't one can't be checked against the menu, so its errors come alone.
        IReadOnlyDictionary<string, string[]> errors = Configure(
            NewFlag(),
            """{"type":"gradual"}""",
            offVariation: "maybe"
        );

        errors.Keys.ShouldBe(["Rollout"]);
    }

    // ---------------------------------------------------------------- Against the menu

    [Fact]
    public void TryConfigure_OffVariationNotInTheMenu_ReturnsAnOffVariationError()
    {
        FlagDefinition flag = NewFlag();

        IReadOnlyDictionary<string, string[]> errors = Configure(
            flag,
            OnForEveryone,
            offVariation: "OFF"
        );

        errors.Keys.ShouldBe(["OffVariation"]);
        errors["OffVariation"].ShouldBe(["The Off Variation 'OFF' isn't in the Flag's menu."]);
        ShouldBeUnchanged(flag);
    }

    [Theory]
    [InlineData("""{"type":"everyone","variation":"maybe"}""", "maybe")]
    [InlineData(
        """{"type":"percentage","percentage":50,"variation":"on","otherwise":"later"}""",
        "later"
    )]
    [InlineData(
        """{"type":"roles","roles":["beta"],"variation":"later","otherwise":"off"}""",
        "later"
    )]
    public void TryConfigure_RolloutServesAVariationNotInTheMenu_ReturnsARolloutError(
        string rollout,
        string missing
    )
    {
        FlagDefinition flag = NewFlag();

        IReadOnlyDictionary<string, string[]> errors = Configure(flag, rollout);

        errors.Keys.ShouldBe(["Rollout"]);
        errors["Rollout"]
            .ShouldBe([
                $"The rollout serves Variation '{missing}', which isn't in the Flag's menu.",
            ]);
        ShouldBeUnchanged(flag);
    }

    [Fact]
    public void TryConfigure_OffVariationAndRolloutBothNotInTheMenu_ReportsBoth()
    {
        IReadOnlyDictionary<string, string[]> errors = Configure(
            NewFlag(),
            """{"type":"everyone","variation":"later"}""",
            offVariation: "maybe"
        );

        errors.Keys.ShouldBe(["OffVariation", "Rollout"], ignoreOrder: true);
    }

    /// <summary>A valid <c>roles</c> rollout whose JSON text is exactly <paramref name="length"/> characters.</summary>
    private static string RolesRolloutOfLength(int length)
    {
        const string Prefix = "{\"type\":\"roles\",\"roles\":[\"";
        const string Suffix = "\"],\"variation\":\"on\",\"otherwise\":\"off\"}";
        string rollout = Prefix + new string('r', length - Prefix.Length - Suffix.Length) + Suffix;
        rollout.Length.ShouldBe(length);
        return rollout;
    }
}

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
    public void TryConfigure_RolloutOfExactlyTheMaxSize_IsAccepted()
    {
        string rollout = RulesRolloutOfBytes(EnvironmentConfigRules.MaxRolloutBytes);

        Configure(NewFlag(), rollout).ShouldBeEmpty();
    }

    [Fact]
    public void TryConfigure_RolloutOverTheMaxSize_IsRejected()
    {
        string rollout = RulesRolloutOfBytes(EnvironmentConfigRules.MaxRolloutBytes + 1);

        IReadOnlyDictionary<string, string[]> errors = Configure(NewFlag(), rollout);

        errors.Keys.ShouldBe(["Rollout"]);
        errors["Rollout"].ShouldBe(["'rollout' must be at most 32768 bytes of JSON."]);
    }

    [Fact]
    public void TryConfigure_RolloutSize_IsMeasuredInUtf8Bytes()
    {
        // Fewer characters than the limit, but "é" is two bytes in UTF-8.
        string rollout = RulesRolloutOfBytes(EnvironmentConfigRules.MaxRolloutBytes + 2, 'é');
        rollout.Length.ShouldBeLessThan(EnvironmentConfigRules.MaxRolloutBytes);

        Configure(NewFlag(), rollout).Keys.ShouldBe(["Rollout"]);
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
    // The older types report at "Rollout", as their other errors do, until #160 removes them; rules at the path.
    [InlineData("""{"type":"everyone","variation":"maybe"}""", "variation", "maybe", "Rollout")]
    [InlineData(
        """{"type":"percentage","percentage":50,"variation":"on","otherwise":"later"}""",
        "otherwise",
        "later",
        "Rollout"
    )]
    [InlineData(
        """{"type":"roles","roles":["beta"],"variation":"later","otherwise":"off"}""",
        "variation",
        "later",
        "Rollout"
    )]
    [InlineData(
        """{"type":"rules","rules":[{"conditions":[{"attribute":"userId","operator":"in","values":["u-1"]}],"serve":{"variation":"on"}},{"conditions":[{"attribute":"roles","operator":"in","values":["qa"]}],"serve":{"variation":"later"}}],"fallthrough":{"variation":"off"}}""",
        "rules[1].serve.variation",
        "later",
        "Rollout.rules[1].serve.variation"
    )]
    [InlineData(
        """{"type":"rules","rules":[],"fallthrough":{"variation":"later"}}""",
        "fallthrough.variation",
        "later",
        "Rollout.fallthrough.variation"
    )]
    public void TryConfigure_RolloutServesAVariationNotInTheMenu_ReturnsAnErrorNamingTheField(
        string rollout,
        string path,
        string missing,
        string key
    )
    {
        FlagDefinition flag = NewFlag();

        IReadOnlyDictionary<string, string[]> errors = Configure(flag, rollout);

        errors.Keys.ShouldBe([key]);
        errors[key]
            .ShouldBe([$"'{path}' serves Variation '{missing}', which isn't in the Flag's menu."]);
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

    /// <summary>
    /// A valid <c>rules</c> rollout, within every count and length limit, whose JSON text is exactly
    /// <paramref name="bytes"/> bytes of UTF-8, made of one <c>userId in</c> Condition with values of
    /// <paramref name="fill"/> (one or two bytes).
    /// </summary>
    private static string RulesRolloutOfBytes(int bytes, char fill = 'u')
    {
        const string Prefix =
            """{"type":"rules","rules":[{"conditions":[{"attribute":"userId","operator":"in","values":[""";
        const string Suffix =
            """]}],"serve":{"variation":"on"}}],"fallthrough":{"variation":"off"}}""";
        int width = System.Text.Encoding.UTF8.GetByteCount(fill.ToString());
        int remaining = bytes - Prefix.Length - Suffix.Length;
        List<string> values = [];
        while (remaining > 0)
        {
            // Each value costs its quotes and a comma, except the first.
            int overhead = values.Count == 0 ? 2 : 3;
            int chars = Math.Min(200, (remaining - overhead) / width);
            values.Add("\"" + new string(fill, chars) + "\"");
            remaining -= overhead + (chars * width);
            if (remaining is > 0 and < 4 + 3)
            {
                // Too little left for another value: widen this one with single-byte characters.
                values[^1] = values[^1].Insert(1, new string('u', remaining));
                remaining = 0;
            }
        }

        string rollout = Prefix + string.Join(",", values) + Suffix;
        System.Text.Encoding.UTF8.GetByteCount(rollout).ShouldBe(bytes);
        return rollout;
    }
}

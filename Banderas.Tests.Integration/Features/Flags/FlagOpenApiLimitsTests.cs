using System.Text.Json;
using Banderas.Api.Features.RemoteEvaluation;
using Banderas.Api.Shared;
using Banderas.Domain.ValueObjects;
using Banderas.Tests.Integration.Fixtures;
using Shouldly;

namespace Banderas.Tests.Integration.Features.Flags;

/// <summary>
/// The limits the <c>v1</c> OpenAPI document publishes for Flag requests are the Domain constants (#138).
/// The XML docs spell the numbers out as text, so changing a constant without updating the docs fails
/// here, not silently in a client. The snapshot can't catch that: the document doesn't change.
/// </summary>
[Collection("Integration")]
[Trait("Category", "Integration")]
public sealed class FlagOpenApiLimitsTests : IntegrationTestBase
{
    private const string Create = "CreateFlagDefinitionRequest";
    private const string Update = "UpdateFlagDefinitionRequest";

    public FlagOpenApiLimitsTests(BanderasApiFactory factory)
        : base(factory) { }

    [Theory]
    [InlineData(Create)]
    [InlineData(Update)]
    public async Task Tags_PublishTheDomainLimitsAndTheCharacterRuleInWordsAsync(string schema)
    {
        string tags = await PropertyDescriptionAsync(schema, "tags");

        tags.ShouldContain(
            $"at most {FlagTags.MaxCount}, each at most {FlagTags.MaxLength} characters",
            Case.Sensitive
        );
        tags.ShouldContain("lowercase letters, digits, hyphens and underscores", Case.Sensitive);
        tags.ShouldNotContain("^", Case.Sensitive);
    }

    [Fact]
    public async Task Key_PublishesTheDomainPatternAsync()
    {
        string key = await PropertyDescriptionAsync(Create, "key");

        key.ShouldContain($"`{FlagKey.Pattern}`", Case.Sensitive);
    }

    [Theory]
    [InlineData(Create)]
    [InlineData(Update)]
    public async Task Name_PublishesTheDomainMaxLengthAsync(string schema)
    {
        string name = await PropertyDescriptionAsync(schema, "name");

        name.ShouldContain($"1–{FlagName.MaxLength} characters", Case.Sensitive);
    }

    [Theory]
    [InlineData(Create)]
    [InlineData(Update)]
    public async Task Description_PublishesTheDomainMaxLengthAsync(string schema)
    {
        string description = await PropertyDescriptionAsync(schema, "description");

        // Create's sentence starts "Optional, at most", Update's starts "At most".
        description.ShouldContain(
            $"at most {FlagDescription.MaxLength} characters",
            Case.Insensitive
        );
    }

    [Theory]
    [InlineData(Create)]
    [InlineData(Update)]
    public async Task Variations_PublishTheDomainMenuSizeAsync(string schema)
    {
        string variations = await PropertyDescriptionAsync(schema, "variations");

        variations.ShouldContain($"1–{VariationMenu.MaxCount} entries", Case.Sensitive);
    }

    [Fact]
    public async Task VariationKey_PublishesTheDomainPatternAndMaxLengthAsync()
    {
        string key = await PropertyDescriptionAsync("VariationRequest", "key");

        key.ShouldContain($"`{Variation.KeyPattern}`", Case.Sensitive);
        key.ShouldContain($"at most {Variation.MaxKeyLength} characters", Case.Sensitive);
    }

    // ---------------------------------------------------------------- Rollout (#157): the writer's limits

    [Fact]
    public async Task RulesRollout_PublishesTheRuleCountAndDocumentSizeAsync()
    {
        JsonElement rules = await PropertyAsync("RulesRollout", "rules");

        rules.GetProperty("maxItems").GetInt32().ShouldBe(EnvironmentConfigRules.MaxRules);
        (await SchemaDescriptionAsync("RulesRollout")).ShouldContain(
            $"At most {EnvironmentConfigRules.MaxRolloutBytes} bytes of JSON",
            Case.Sensitive
        );
    }

    [Fact]
    public async Task RolloutRule_PublishesTheConditionCountAsync()
    {
        JsonElement conditions = await PropertyAsync("RolloutRule", "conditions");

        conditions.GetProperty("minItems").GetInt32().ShouldBe(1);
        conditions
            .GetProperty("maxItems")
            .GetInt32()
            .ShouldBe(EnvironmentConfigRules.MaxConditionsPerRule);
    }

    [Fact]
    public async Task RolloutCondition_PublishesTheValueCountAndLengthAsync()
    {
        JsonElement values = await PropertyAsync("RolloutCondition", "values");

        values.GetProperty("minItems").GetInt32().ShouldBe(1);
        values
            .GetProperty("maxItems")
            .GetInt32()
            .ShouldBe(EnvironmentConfigRules.MaxValuesPerCondition);
        values.GetProperty("items").GetProperty("minLength").GetInt32().ShouldBe(1);
        values
            .GetProperty("items")
            .GetProperty("maxLength")
            .GetInt32()
            .ShouldBe(EnvironmentConfigRules.MaxConditionValueLength);
    }

    [Fact]
    public async Task RolloutCondition_PublishesTheAttributeNameLengthAsync()
    {
        JsonElement attribute = await PropertyAsync("RolloutCondition", "attribute");

        attribute.GetProperty("minLength").GetInt32().ShouldBe(1);
        attribute.GetProperty("maxLength").GetInt32().ShouldBe(AttributeNameRules.MaxLength);
        attribute
            .GetProperty("description")
            .GetString()!
            .ShouldContain(AttributeNameRules.Description, Case.Sensitive);
    }

    [Fact]
    public async Task EvaluateRequestAttributes_PublishTheValidatorsLimitsAsync()
    {
        JsonElement attributes = await PropertyAsync("EvaluateFlagRequest", "attributes");

        attributes
            .GetProperty("maxProperties")
            .GetInt32()
            .ShouldBe(EvaluateFlagRequestValidator.MaxAttributes);
        JsonElement value = attributes.GetProperty("additionalProperties");
        value
            .GetProperty("maxLength")
            .GetInt32()
            .ShouldBe(EvaluateFlagRequestValidator.MaxAttributeStringLength);
        value
            .GetProperty("type")
            .EnumerateArray()
            .Select(t => t.GetString())
            .ShouldBe(["boolean", "number", "string"], ignoreOrder: true);

        // The XML doc writes the numbers as text, so a constant changed without the doc fails here.
        string description = attributes.GetProperty("description").GetString()!;
        description.ShouldContain(
            $"at most {EvaluateFlagRequestValidator.MaxAttributes}, each a string (at most "
                + $"{EvaluateFlagRequestValidator.MaxAttributeStringLength}",
            Case.Sensitive
        );
        description.ShouldContain($"1–{AttributeNameRules.MaxLength} characters", Case.Sensitive);
    }

    [Fact]
    public async Task ConfigRequestRollout_SpellsOutTheWritersLimitsAsync()
    {
        // The XML doc writes the numbers as text, so a constant changed without the doc fails here.
        string rollout = await PropertyDescriptionAsync(
            "UpdateEnvironmentConfigRequest",
            "rollout"
        );

        rollout.ShouldContain(
            $"At most {EnvironmentConfigRules.MaxRolloutBytes} bytes of JSON",
            Case.Sensitive
        );
        rollout.ShouldContain(
            $"At most {EnvironmentConfigRules.MaxRules} Rules, "
                + $"{EnvironmentConfigRules.MaxConditionsPerRule} Conditions per Rule, "
                + $"{EnvironmentConfigRules.MaxValuesPerCondition} values per Condition, "
                + $"each string value 1–{EnvironmentConfigRules.MaxConditionValueLength} characters",
            Case.Sensitive
        );
    }

    private async Task<JsonElement> PropertyAsync(string schema, string property)
    {
        using JsonDocument document = JsonDocument.Parse(
            await OpenApiDocuments.V1JsonAsync(Factory.Services)
        );
        return document
            .RootElement.GetProperty("components")
            .GetProperty("schemas")
            .GetProperty(schema)
            .GetProperty("properties")
            .GetProperty(property)
            .Clone();
    }

    private async Task<string> SchemaDescriptionAsync(string schema)
    {
        using JsonDocument document = JsonDocument.Parse(
            await OpenApiDocuments.V1JsonAsync(Factory.Services)
        );
        return document
                .RootElement.GetProperty("components")
                .GetProperty("schemas")
                .GetProperty(schema)
                .GetProperty("description")
                .GetString()
            ?? "";
    }

    /// <summary>A property's description, with the XML doc's line wraps read as spaces.</summary>
    private async Task<string> PropertyDescriptionAsync(string schema, string property)
    {
        using JsonDocument document = JsonDocument.Parse(
            await OpenApiDocuments.V1JsonAsync(Factory.Services)
        );
        return document
                .RootElement.GetProperty("components")
                .GetProperty("schemas")
                .GetProperty(schema)
                .GetProperty("properties")
                .GetProperty(property)
                .GetProperty("description")
                .GetString()
                ?.ReplaceLineEndings(" ")
            ?? "";
    }
}

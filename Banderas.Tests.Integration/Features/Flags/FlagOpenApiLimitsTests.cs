using System.Text.Json;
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

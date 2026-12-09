using Banderas.Api.Infrastructure.Persistence;
using Banderas.Domain.Enums;
using Banderas.Domain.ValueObjects;
using Shouldly;

namespace Banderas.Tests.Integration.Infrastructure.Persistence;

[Trait("Category", "Unit")]
public sealed class VariationListConverterTests
{
    private static readonly VariationListConverter Converter = new();

    private static string ToProvider(IReadOnlyList<Variation> input) =>
        (string)Converter.ConvertToProvider.Invoke(input)!;

    private static IReadOnlyList<Variation> FromProvider(string json) =>
        (IReadOnlyList<Variation>)Converter.ConvertFromProvider.Invoke(json)!;

    [Fact]
    [Trait("Category", "Unit")]
    public void RoundTrip_BooleanMenu_PreservesOrder()
    {
        IReadOnlyList<Variation> input =
        [
            new("off", VariationKind.Boolean, "false"),
            new("on", VariationKind.Boolean, "true"),
        ];

        string json = ToProvider(input);
        IReadOnlyList<Variation> roundTripped = FromProvider(json);

        roundTripped.Count.ShouldBe(2);
        roundTripped[0].ShouldBe(input[0]);
        roundTripped[1].ShouldBe(input[1]);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void RoundTrip_NumberMenu_PreservesValues()
    {
        IReadOnlyList<Variation> input =
        [
            new("low", VariationKind.Number, "0"),
            new("mid", VariationKind.Number, "50"),
            new("high", VariationKind.Number, "100"),
        ];

        IReadOnlyList<Variation> roundTripped = FromProvider(ToProvider(input));

        roundTripped.ShouldBe(input);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void RoundTrip_StringMenu_PreservesJsonEncodedValues()
    {
        IReadOnlyList<Variation> input =
        [
            new("control", VariationKind.String, "\"control\""),
            new("treatment", VariationKind.String, "\"red-button\""),
        ];

        IReadOnlyList<Variation> roundTripped = FromProvider(ToProvider(input));

        roundTripped.ShouldBe(input);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void RoundTrip_JsonMenu_PreservesNestedShape()
    {
        IReadOnlyList<Variation> input =
        [
            new("variant-a", VariationKind.Json, "{\"theme\":\"dark\"}"),
            new("variant-b", VariationKind.Json, "{\"theme\":\"light\"}"),
        ];

        IReadOnlyList<Variation> roundTripped = FromProvider(ToProvider(input));

        roundTripped.ShouldBe(input);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void WriteShape_EmitsCamelCaseAndEnumAsString()
    {
        IReadOnlyList<Variation> input = [new("off", VariationKind.Boolean, "false")];

        string json = ToProvider(input);

        json.ShouldContain("\"key\":\"off\"", Case.Sensitive);
        json.ShouldContain("\"kind\":\"Boolean\"", Case.Sensitive);
        json.ShouldContain("\"value\":\"false\"", Case.Sensitive);
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void ConvertFromProvider_NullJsonPayload_ReturnsEmptyList()
    {
        // Defensive: migration backfill guarantees NOT NULL, but a hand-edited
        // row or future migration regression should not throw a NullReferenceException
        // at the converter — return empty so the domain invariant catches it.
        IReadOnlyList<Variation> result = FromProvider("null");

        result.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Category", "Unit")]
    public void ConvertFromProvider_EmptyJsonArray_ReturnsEmptyList()
    {
        IReadOnlyList<Variation> result = FromProvider("[]");

        result.ShouldBeEmpty();
    }
}

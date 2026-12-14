using System.Globalization;
using System.Text.Json;
using Banderas.Evaluation;
using Shouldly;

namespace Banderas.Tests.EvaluationEngine;

[Trait("Category", "Unit")]
public sealed class AttributeValueTests
{
    [Fact]
    public void Numbers_AreEqualAsDecimals_WithTheSameHash()
    {
        AttributeValue a = 0.3m;
        AttributeValue b = 0.30m;

        a.ShouldBe(b);
        a.GetHashCode().ShouldBe(b.GetHashCode());
    }

    [Fact]
    public void ValuesOfDifferentKinds_AreNeverEqual()
    {
        AttributeValue.FromString("40").ShouldNotBe(AttributeValue.FromDecimal(40m));
        AttributeValue.FromString("true").ShouldNotBe(AttributeValue.FromBoolean(true));
        AttributeValue.FromDecimal(1m).ShouldNotBe(AttributeValue.FromBoolean(true));
    }

    [Fact]
    public void AValue_IsNeverEqualToNull()
    {
        AttributeValue.FromString("a").Equals(null).ShouldBeFalse();
        AttributeValue.FromDecimal(0m).Equals((object?)null).ShouldBeFalse();
    }

    [Fact]
    public void FromString_RejectsNull()
    {
        Should.Throw<ArgumentNullException>(() => AttributeValue.FromString(null!));
    }

    [Fact]
    public void Strings_AreEqualOrdinally()
    {
        AttributeValue.FromString("NL").ShouldBe(AttributeValue.FromString("NL"));
        AttributeValue.FromString("NL").ShouldNotBe(AttributeValue.FromString("nl"));
    }

    [Fact]
    public void EachKind_ExposesOnlyItsOwnValue()
    {
        AttributeValue text = "a";
        AttributeValue number = 2m;
        AttributeValue boolean = false;

        (text.Kind, text.StringValue, text.NumberValue, text.BooleanValue).ShouldBe(
            (AttributeValueKind.String, "a", null, null)
        );
        (number.Kind, number.StringValue, number.NumberValue, number.BooleanValue).ShouldBe(
            (AttributeValueKind.Number, null, 2m, null)
        );
        (boolean.Kind, boolean.StringValue, boolean.NumberValue, boolean.BooleanValue).ShouldBe(
            (AttributeValueKind.Boolean, null, null, false)
        );
    }

    [Theory]
    [InlineData("\"NL\"")]
    [InlineData("0.30")]
    [InlineData("-5")]
    [InlineData("true")]
    [InlineData("false")]
    public void Json_RoundTripsAsAPlainValue(string json)
    {
        AttributeValue value = JsonSerializer.Deserialize<AttributeValue>(json)!;

        JsonSerializer.Serialize(value).ShouldBe(json);
        value.ToString().ShouldBe(json);
    }

    [Theory]
    [InlineData("[1]")]
    [InlineData("{}")]
    [InlineData("1e30")]
    [InlineData("50.00000000000000000000000000001")]
    public void Json_RejectsAnythingButAStringNumberOrBoolean(string json)
    {
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<AttributeValue>(json));
    }

    [Theory]
    [InlineData("50.000", "50.000")]
    [InlineData("1E2", "100")]
    [InlineData("-35e-3", "-0.035")]
    [InlineData("-0.0350", "-0.0350")]
    [InlineData("0e5", "0")]
    [InlineData("-0", "0")]
    [InlineData("0e-99999999999999999999", "0")]
    [InlineData("79228162514264337593543950335", "79228162514264337593543950335")]
    [InlineData("0.0000000000000000000000000001", "0.0000000000000000000000000001")]
    public void TryFromJson_ReadsANumberADecimalHoldsExactly(string json, string expected)
    {
        using JsonDocument document = JsonDocument.Parse(json);

        AttributeValue.TryFromJson(document.RootElement, out AttributeValue? value).ShouldBeTrue();

        value.ShouldBe(
            AttributeValue.FromDecimal(decimal.Parse(expected, CultureInfo.InvariantCulture))
        );
    }

    [Theory]
    [InlineData("50.00000000000000000000000000001")]
    [InlineData("1e-30")]
    [InlineData("0.00000000000000000000000000001")]
    [InlineData("1e30")]
    [InlineData("79228162514264337593543950336")]
    [InlineData("1e99999999999999999999")]
    [InlineData("1e-99999999999999999999")]
    [InlineData("-50.00000000000000000000000000001")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void TryFromJson_RejectsAnythingADecimalCantHoldExactly_AndNonScalars(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);

        AttributeValue.TryFromJson(document.RootElement, out AttributeValue? value).ShouldBeFalse();
        value.ShouldBeNull();
    }

    [Theory]
    [InlineData("\"NL\"", AttributeValueKind.String)]
    [InlineData("true", AttributeValueKind.Boolean)]
    [InlineData("false", AttributeValueKind.Boolean)]
    [InlineData("7", AttributeValueKind.Number)]
    public void TryFromJson_ReadsEachScalarKind(string json, AttributeValueKind kind)
    {
        using JsonDocument document = JsonDocument.Parse(json);

        AttributeValue.TryFromJson(document.RootElement, out AttributeValue? value).ShouldBeTrue();

        value.ToString().ShouldBe(json);
        value.Kind.ShouldBe(kind);
    }

    [Fact]
    public void Context_MatchesAttributeNamesCaseSensitively_WhateverTheGivenComparer()
    {
        EvaluationContext context = new("u-1")
        {
            Attributes = new Dictionary<string, AttributeValue>(StringComparer.OrdinalIgnoreCase)
            {
                ["country"] = "NL",
            },
        };

        context.Attributes.ContainsKey("country").ShouldBeTrue();
        context.Attributes.ContainsKey("Country").ShouldBeFalse();
    }

    [Fact]
    public void Context_WithoutAttributes_HasAnEmptyMap()
    {
        new EvaluationContext("u-1").Attributes.ShouldBeEmpty();
        new EvaluationContext("u-1") { Attributes = null }.Attributes.ShouldBeEmpty();
    }
}

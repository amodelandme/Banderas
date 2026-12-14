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
    public void Json_RejectsAnythingButAStringNumberOrBoolean(string json)
    {
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<AttributeValue>(json));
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

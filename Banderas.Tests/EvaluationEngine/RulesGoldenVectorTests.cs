using System.Text.Json;
using Banderas.Evaluation;
using Shouldly;

namespace Banderas.Tests.EvaluationEngine;

/// <summary>
/// Runs <c>rules-golden-vectors.json</c>, the language-neutral cases every SDK must pass for <c>rules</c>
/// rollouts (spec #154): Flag + Rollout + context → Variation key, Reason, Rule index and error code. Error
/// messages are never part of a vector; their wording is pinned in <see cref="RolloutParseTests"/>.
/// </summary>
[Trait("Category", "Unit")]
public sealed class RulesGoldenVectorTests
{
    private const string VectorsFileName = "rules-golden-vectors.json";

    public static TheoryData<string> Descriptions()
    {
        TheoryData<string> data = [];
        foreach (JsonElement vector in Vectors())
        {
            data.Add(vector.GetProperty("description").GetString()!);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Descriptions))]
    public void Evaluate_MatchesGoldenVector(string description)
    {
        JsonElement vector = Vectors()
            .Single(v => v.GetProperty("description").GetString() == description);
        JsonElement flag = vector.GetProperty("flag");
        RulesetFlag rulesetFlag = new(
            flag.GetProperty("key").GetString()!,
            [
                .. flag.GetProperty("variations")
                    .EnumerateArray()
                    .Select(v => new RulesetVariation(
                        v.GetProperty("key").GetString()!,
                        Enum.Parse<VariationKind>(
                            v.GetProperty("kind").GetString()!,
                            ignoreCase: true
                        ),
                        v.GetProperty("value").GetRawText()
                    )),
            ],
            flag.GetProperty("salt").GetString()!,
            flag.GetProperty("isOn").GetBoolean(),
            flag.GetProperty("offVariation").GetString()!,
            OptionalRawJson(vector, "rollout")
        );
        JsonElement context = vector.GetProperty("context");
        EvaluationContext evaluationContext = new(
            OptionalString(context, "userId"),
            context.TryGetProperty("roles", out JsonElement roles)
                ? [.. roles.EnumerateArray().Select(r => r.GetString()!)]
                : null
        )
        {
            Attributes = context.TryGetProperty("attributes", out JsonElement attributes)
                ? attributes.Deserialize<Dictionary<string, AttributeValue>>()
                : null,
        };

        EvaluationDetail detail = Evaluator.Evaluate(
            new Ruleset([rulesetFlag]),
            OptionalString(vector, "evaluatedKey") ?? rulesetFlag.Key,
            evaluationContext
        );

        JsonElement expected = vector.GetProperty("expected");
        (detail.VariationKey, detail.Reason, detail.RuleIndex, detail.ErrorCode).ShouldBe(
            (
                OptionalString(expected, "variationKey"),
                Enum.Parse<EvaluationReason>(expected.GetProperty("reason").GetString()!),
                expected.GetProperty("ruleIndex").ValueKind == JsonValueKind.Null
                    ? (int?)null
                    : expected.GetProperty("ruleIndex").GetInt32(),
                OptionalString(expected, "errorCode") is { } code
                    ? Enum.Parse<EvaluationErrorCode>(code)
                    : (EvaluationErrorCode?)null
            ),
            customMessage: $"{description}: {detail.ErrorMessage}"
        );
    }

    private static string? OptionalString(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static string? OptionalRawJson(JsonElement element, string property) =>
        element.GetProperty(property) is { ValueKind: not JsonValueKind.Null } value
            ? value.GetRawText()
            : null;

    private static JsonElement[] Vectors()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "EvaluationEngine", VectorsFileName);
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(path));
        return
        [
            .. document.RootElement.GetProperty("vectors").EnumerateArray().Select(v => v.Clone()),
        ];
    }
}

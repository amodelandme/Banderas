using Banderas.Evaluation;
using Shouldly;

namespace Banderas.Tests.EvaluationEngine;

/// <summary>
/// The threshold rule (ADR-0006): a user is included when Bucket &lt; percentage × 100.
/// </summary>
[Trait("Category", "Unit")]
public sealed class BucketingInclusionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(5_000)]
    [InlineData(9_999)]
    public void IsIncluded_WhenPercentageIsZero_IncludesNobody(int bucket)
    {
        Bucketing.IsIncluded(bucket, 0m).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5_000)]
    [InlineData(9_999)]
    public void IsIncluded_WhenPercentageIsOneHundred_IncludesEverybody(int bucket)
    {
        Bucketing.IsIncluded(bucket, 100m).ShouldBeTrue();
    }

    // decimal can't appear in an attribute, so these cases live in TheoryData.
    public static TheoryData<decimal, int, bool> FractionalThresholds =>
        new()
        {
            { 0.01m, 0, true },
            { 0.01m, 1, false },
            { 12.5m, 1_249, true },
            { 12.5m, 1_250, false },
            { 33.33m, 3_332, true },
            { 33.33m, 3_333, false },
            // 0.29 × 100 is 28.999999999999996 in a double: the threshold must stay exact.
            { 0.29m, 28, true },
            { 0.29m, 29, false },
        };

    [Theory]
    [MemberData(nameof(FractionalThresholds))]
    public void IsIncluded_WhenPercentageIsFractional_SplitsExactlyAtPercentageTimesOneHundred(
        decimal percentage,
        int bucket,
        bool expected
    )
    {
        Bucketing.IsIncluded(bucket, percentage).ShouldBe(expected);
    }
}

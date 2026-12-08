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

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void IsIncluded_WhenPercentageIsOneHundredth_IncludesOnlyBucketZero(
        int bucket,
        bool expected
    )
    {
        Bucketing.IsIncluded(bucket, 0.01m).ShouldBe(expected);
    }

    [Theory]
    [InlineData(1_249, true)]
    [InlineData(1_250, false)]
    public void IsIncluded_WhenPercentageIsTwelvePointFive_SplitsAtBucket1250(
        int bucket,
        bool expected
    )
    {
        Bucketing.IsIncluded(bucket, 12.5m).ShouldBe(expected);
    }

    [Theory]
    [InlineData(3_332, true)]
    [InlineData(3_333, false)]
    public void IsIncluded_WhenPercentageHasTwoDecimalPlaces_SplitsAtExactThreshold(
        int bucket,
        bool expected
    )
    {
        Bucketing.IsIncluded(bucket, 33.33m).ShouldBe(expected);
    }
}

using Banderas.Api.Infrastructure.Http;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Banderas.Tests.Infrastructure.Http;

public sealed class RateLimitOptionsValidatorTests
{
    private readonly RateLimitOptionsValidator _validator = new();

    [Fact]
    public void Validate_TheDefaults_Succeed()
    {
        ValidateOptionsResult result = _validator.Validate(null, new RateLimitOptions());

        result.Succeeded.ShouldBeTrue(result.FailureMessage);
    }

    [Fact]
    public void Validate_AnUnusableBudget_NamesEachBadSetting()
    {
        RateLimitOptions options = new()
        {
            HealthAnalysis = new TokenBucketBudget
            {
                TokenLimit = 0,
                TokensPerPeriod = -1,
                ReplenishmentPeriod = TimeSpan.Zero,
            },
        };

        ValidateOptionsResult result = _validator.Validate(null, options);

        result.Failed.ShouldBeTrue();
        result.Failures.ShouldBe([
            "RateLimits:HealthAnalysis:TokenLimit must be greater than 0.",
            "RateLimits:HealthAnalysis:TokensPerPeriod must be greater than 0.",
            "RateLimits:HealthAnalysis:ReplenishmentPeriod must be longer than zero.",
        ]);
    }
}

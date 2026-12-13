using Banderas.Api.Infrastructure.Http;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Banderas.Tests.Infrastructure.Http;

public sealed class RateLimitOptionsValidatorTests
{
    private readonly RateLimitOptionsValidator _validator = new();

    private static TokenBucketBudget Usable() =>
        new()
        {
            TokenLimit = 10,
            TokensPerPeriod = 1,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
        };

    private static RateLimitOptions AllUsable() =>
        new()
        {
            Management = Usable(),
            HealthAnalysis = Usable(),
            ServerKey = Usable(),
            ClientKey = Usable(),
            NoCredential = Usable(),
        };

    [Fact]
    public void Validate_UsableBudgets_Succeed()
    {
        ValidateOptionsResult result = _validator.Validate(null, AllUsable());

        result.Succeeded.ShouldBeTrue(result.FailureMessage);
    }

    [Fact]
    public void Validate_ACategoryLeftOutOfConfiguration_Fails()
    {
        RateLimitOptions options = AllUsable();
        options.NoCredential = new TokenBucketBudget();

        ValidateOptionsResult result = _validator.Validate(null, options);

        result.Failures.ShouldBe([
            "RateLimits:NoCredential:TokenLimit must be greater than 0.",
            "RateLimits:NoCredential:TokensPerPeriod must be greater than 0.",
            "RateLimits:NoCredential:ReplenishmentPeriod must be longer than zero.",
        ]);
    }

    [Fact]
    public void Validate_AnUnusableBudget_NamesEachBadSetting()
    {
        RateLimitOptions options = AllUsable();
        options.HealthAnalysis = new TokenBucketBudget
        {
            TokenLimit = 0,
            TokensPerPeriod = -1,
            ReplenishmentPeriod = TimeSpan.FromSeconds(-1),
        };

        ValidateOptionsResult result = _validator.Validate(null, options);

        result.Failures.ShouldBe([
            "RateLimits:HealthAnalysis:TokenLimit must be greater than 0.",
            "RateLimits:HealthAnalysis:TokensPerPeriod must be greater than 0.",
            "RateLimits:HealthAnalysis:ReplenishmentPeriod must be longer than zero.",
        ]);
    }
}

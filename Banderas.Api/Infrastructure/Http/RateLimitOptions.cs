using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// The rate-limit categories (#127), the spec's partitions: each holds one token bucket per caller. A request draws
/// from exactly one, chosen by its credential and route; see
/// <see cref="RateLimits"/>.
/// </summary>
public enum RateLimitCategory
{
    /// <summary>A person's management requests, keyed by user ID.</summary>
    Management,

    /// <summary>A person's Health Analysis runs, keyed by user ID. Each one calls the AI, so it has its own, small budget.</summary>
    HealthAnalysis,

    /// <summary>Evaluations with a Server Key, keyed by the key.</summary>
    ServerKey,

    /// <summary>Evaluations with a Client Key, keyed by the key.</summary>
    ClientKey,

    /// <summary>Requests without a valid credential, keyed by client IP.</summary>
    NoCredential,
}

/// <summary>
/// One category's budget: each caller in it gets a token bucket that holds up to <see cref="TokenLimit"/> tokens, each request takes one, and
/// <see cref="TokensPerPeriod"/> come back every <see cref="ReplenishmentPeriod"/>. A full bucket allows a burst of
/// <see cref="TokenLimit"/>; the sustained rate is <see cref="TokensPerPeriod"/> per period.
/// </summary>
public sealed class TokenBucketBudget
{
    public int TokenLimit { get; set; }

    public int TokensPerPeriod { get; set; }

    public TimeSpan ReplenishmentPeriod { get; set; }

    /// <summary>No queue: a request past the budget is refused at once, never held.</summary>
    internal TokenBucketRateLimiterOptions ToLimiterOptions() =>
        new()
        {
            TokenLimit = TokenLimit,
            TokensPerPeriod = TokensPerPeriod,
            ReplenishmentPeriod = ReplenishmentPeriod,
            QueueLimit = 0,
            AutoReplenishment = true,
        };
}

/// <summary>
/// The budgets of the rate-limit categories, from the <c>RateLimits</c> section. The defaults are the spec's
/// starting budgets (#122), with tokens coming back a few at a time rather than all at once at the end of the
/// window, so a caller who spent the budget waits seconds, not the rest of the minute.
/// </summary>
public sealed class RateLimitOptions
{
    public const string SectionName = "RateLimits";

    /// <summary>120 a minute: 2 a second.</summary>
    public TokenBucketBudget Management { get; set; } =
        new()
        {
            TokenLimit = 120,
            TokensPerPeriod = 2,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
        };

    /// <summary>10 an hour: 1 every 6 minutes.</summary>
    public TokenBucketBudget HealthAnalysis { get; set; } =
        new()
        {
            TokenLimit = 10,
            TokensPerPeriod = 1,
            ReplenishmentPeriod = TimeSpan.FromMinutes(6),
        };

    /// <summary>1,200 a minute: 20 a second.</summary>
    public TokenBucketBudget ServerKey { get; set; } =
        new()
        {
            TokenLimit = 1_200,
            TokensPerPeriod = 20,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
        };

    /// <summary>6,000 a minute: 100 a second. A Client Key is shared by every browser of an app.</summary>
    public TokenBucketBudget ClientKey { get; set; } =
        new()
        {
            TokenLimit = 6_000,
            TokensPerPeriod = 100,
            ReplenishmentPeriod = TimeSpan.FromSeconds(1),
        };

    /// <summary>30 a minute: 1 every 2 seconds.</summary>
    public TokenBucketBudget NoCredential { get; set; } =
        new()
        {
            TokenLimit = 30,
            TokensPerPeriod = 1,
            ReplenishmentPeriod = TimeSpan.FromSeconds(2),
        };

    public TokenBucketBudget For(RateLimitCategory category) =>
        category switch
        {
            RateLimitCategory.Management => Management,
            RateLimitCategory.HealthAnalysis => HealthAnalysis,
            RateLimitCategory.ServerKey => ServerKey,
            RateLimitCategory.ClientKey => ClientKey,
            RateLimitCategory.NoCredential => NoCredential,
            _ => throw new ArgumentOutOfRangeException(nameof(category), category, null),
        };
}

/// <summary>
/// Fails startup on a budget the limiter can't use (a zero or negative value), instead of throwing on the first
/// request that reaches that category.
/// </summary>
internal sealed class RateLimitOptionsValidator : IValidateOptions<RateLimitOptions>
{
    public ValidateOptionsResult Validate(string? name, RateLimitOptions options)
    {
        List<string> failures = [];

        foreach (RateLimitCategory category in Enum.GetValues<RateLimitCategory>())
        {
            TokenBucketBudget budget = options.For(category);
            string section = $"{RateLimitOptions.SectionName}:{category}";

            if (budget.TokenLimit <= 0)
            {
                failures.Add($"{section}:TokenLimit must be greater than 0.");
            }

            if (budget.TokensPerPeriod <= 0)
            {
                failures.Add($"{section}:TokensPerPeriod must be greater than 0.");
            }

            if (budget.ReplenishmentPeriod <= TimeSpan.Zero)
            {
                failures.Add($"{section}:ReplenishmentPeriod must be longer than zero.");
            }
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}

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
/// <see cref="TokensPerPeriod"/> come back every <see cref="ReplenishmentPeriod"/>. A full allowance permits a burst of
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
/// The budgets of the rate-limit categories, from the <c>RateLimits</c> section. <c>appsettings.json</c> holds the
/// spec's starting budgets (#122) and is their one source: a category left unset fails startup
/// (<see cref="RateLimitOptionsValidator"/>). There, each allowance holds the whole budget (the burst) and tokens come
/// back a few at a time (the sustained rate), so a caller who spent it waits seconds, not the rest of the window. A
/// caller starting with a full allowance can therefore send up to about twice the budget in the first window.
/// </summary>
public sealed class RateLimitOptions
{
    public const string SectionName = "RateLimits";

    public TokenBucketBudget Management { get; set; } = new();

    /// <summary>Each run calls the AI, so its budget is small and separate from Management.</summary>
    public TokenBucketBudget HealthAnalysis { get; set; } = new();

    public TokenBucketBudget ServerKey { get; set; } = new();

    /// <summary>Larger than a Server Key's: one Client Key is shared by every browser running an app.</summary>
    public TokenBucketBudget ClientKey { get; set; } = new();

    public TokenBucketBudget NoCredential { get; set; } = new();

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
/// Fails startup on a budget the limiter can't use (unset, zero or negative), instead of throwing on the first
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

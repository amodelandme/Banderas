using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Banderas.Api.Infrastructure.Auth;
using Banderas.Domain.Enums;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// The marker that moves a person's requests on an endpoint out of <see cref="RateLimitCategory.Management"/> into
/// another category: Health Analysis. Requests with an SDK Key or no valid credential ignore it.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class PersonRateLimitAttribute(RateLimitCategory category) : Attribute
{
    public RateLimitCategory Category { get; } = category;
}

/// <summary>
/// Rate limits (#127): ASP.NET Core's rate limiter with one global, partitioned token-bucket limiter, per instance.
/// Every request draws from exactly one allowance, keyed by who is calling:
/// <list type="bullet">
/// <item>an SDK Key: <see cref="RateLimitCategory.ServerKey"/> or <see cref="RateLimitCategory.ClientKey"/>, by key ID;</item>
/// <item>a person's JWT: <see cref="RateLimitCategory.Management"/>, or the endpoint's
/// <see cref="PersonRateLimitAttribute"/> category, by user ID;</item>
/// <item>no valid credential: <see cref="RateLimitCategory.NoCredential"/>, by client IP (after Forwarded Headers).</item>
/// </list>
/// Past its budget a request is a 429 ProblemDetails with <c>Retry-After</c>. Endpoints with
/// <c>DisableRateLimiting()</c> (the health probes) are never limited.
/// </summary>
/// <remarks>
/// The limiter runs after authentication and before authorization, so it sees the credential but limits requests
/// authorization would refuse too: a stream of bad tokens spends the client IP's budget. For the evaluate route,
/// <see cref="RouteAuthenticationMiddleware"/> authenticates the SDK Key first, so the key is known here.
/// </remarks>
public static class RateLimits
{
    internal const string TooManyRequestsDetail =
        "Too many requests. Retry after the number of seconds in the Retry-After header.";

    private static readonly TimeSpan FallbackRetryAfter = TimeSpan.FromMinutes(1);

    /// <summary>The allowance a request draws from: its category and whose allowance in it.</summary>
    internal readonly record struct AllowanceKey(RateLimitCategory Category, string Caller);

    public static IServiceCollection AddRateLimits(this IServiceCollection services)
    {
        services
            .AddOptions<RateLimitOptions>()
            .BindConfiguration(RateLimitOptions.SectionName)
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<RateLimitOptions>, RateLimitOptionsValidator>();

        services.AddRateLimiter(_ => { });
        services
            .AddOptions<RateLimiterOptions>()
            .Configure<IOptions<RateLimitOptions>, IOptions<JwtAuthenticationOptions>>(
                (limiter, budgets, jwt) =>
                {
                    limiter.GlobalLimiter = PartitionedRateLimiter.Create<
                        HttpContext,
                        AllowanceKey
                    >(context =>
                    {
                        AllowanceKey key = AllowanceFor(context, jwt.Value);
                        TokenBucketBudget budget = budgets.Value.For(key.Category);
                        return RateLimitPartition.GetTokenBucketLimiter(
                            key,
                            _ => budget.ToLimiterOptions()
                        );
                    });
                    limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
                    limiter.OnRejected = (rejected, _) =>
                        new ValueTask(WriteRejectionAsync(rejected.HttpContext, rejected.Lease));
                }
            );

        return services;
    }

    /// <summary>The allowance <paramref name="context"/>'s request draws from, from its user and endpoint.</summary>
    internal static AllowanceKey AllowanceFor(HttpContext context, JwtAuthenticationOptions jwt)
    {
        ClaimsPrincipal user = context.User;

        // Only the SdkKey scheme issues these claims; checking the identity's scheme keeps a JWT that happens to
        // carry a claim of the same name out of a key's allowance.
        ClaimsIdentity? key = user.Identities.FirstOrDefault(identity =>
            identity.IsAuthenticated
            && identity.AuthenticationType == SdkKeyAuthentication.SchemeName
        );
        if (
            key?.FindFirst(SdkKeyAuthentication.KeyIdClaim)?.Value is { Length: > 0 } keyId
            && Enum.TryParse(
                key.FindFirst(SdkKeyAuthentication.KindClaim)?.Value,
                out SdkKeyKind kind
            )
        )
        {
            // A kind added later gets no allowance by accident: it falls through to the client IP until it has one.
            RateLimitCategory? category = kind switch
            {
                SdkKeyKind.Server => RateLimitCategory.ServerKey,
                SdkKeyKind.Client => RateLimitCategory.ClientKey,
                _ => null,
            };
            if (category is { } keyCategory)
            {
                return new AllowanceKey(keyCategory, keyId);
            }
        }

        if (
            user.Identity?.IsAuthenticated == true
            && user.FindFirst(jwt.UserIdClaim)?.Value is { Length: > 0 } userId
        )
        {
            RateLimitCategory category =
                context.GetEndpoint()?.Metadata.GetMetadata<PersonRateLimitAttribute>()?.Category
                ?? RateLimitCategory.Management;
            return new AllowanceKey(category, userId);
        }

        // No address (an in-process test server, a Unix socket): one shared allowance for all such requests.
        return new AllowanceKey(
            RateLimitCategory.NoCredential,
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown"
        );
    }

    /// <summary>
    /// 429 ProblemDetails with <c>Retry-After</c> in whole seconds, rounded up: how long until the token bucket has a
    /// token again. A token bucket without a queue always says; the fallback only keeps the header present.
    /// </summary>
    private static Task WriteRejectionAsync(HttpContext context, RateLimitLease lease)
    {
        TimeSpan retryAfter = lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan wait)
            ? wait
            : FallbackRetryAfter;
        int seconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
        context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);

        return ProblemResponses.WriteAsync(
            context,
            ProblemResponses.Create(
                context,
                StatusCodes.Status429TooManyRequests,
                TooManyRequestsDetail
            )
        );
    }
}

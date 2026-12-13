using Microsoft.Net.Http.Headers;

namespace Banderas.Api.Infrastructure.Http;

/// <summary>
/// The API's CORS policies (#126). There is no default policy, so a route without <c>[EnableCors]</c> sends no
/// CORS headers and a browser on another origin can't call it: management routes stay that way until the
/// Phase 8 Admin UI.
/// </summary>
public static class CorsPolicies
{
    /// <summary>
    /// Any origin may POST with an <c>Authorization</c> header, without cookies or other credentials: the
    /// evaluate route, called from browsers with a Client Key. The key, not the origin, is the access control.
    /// </summary>
    public const string AnyOrigin = "AnyOrigin";

    /// <summary>How long a browser may reuse a preflight answer. Browsers cap it (Chromium: 2 hours).</summary>
    private static readonly TimeSpan PreflightMaxAge = TimeSpan.FromHours(1);

    public static IServiceCollection AddCorsPolicies(this IServiceCollection services) =>
        services.AddCors(options =>
            options.AddPolicy(
                AnyOrigin,
                policy =>
                    policy
                        .AllowAnyOrigin()
                        .WithMethods(HttpMethods.Post)
                        .WithHeaders(HeaderNames.Authorization, HeaderNames.ContentType)
                        // A browser hides response headers outside the CORS safelist: without this, an app
                        // refused with 429 couldn't read when to retry (#127).
                        .WithExposedHeaders(HeaderNames.RetryAfter)
                        .SetPreflightMaxAge(PreflightMaxAge)
            )
        );
}

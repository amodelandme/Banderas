using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Banderas.Api.Infrastructure.Auth;

/// <summary>
/// Authenticates a request with its route's own schemes (the evaluate route's SdkKey) before the rate limiter, so
/// the limiter knows the key (#127). <c>UseAuthentication</c> runs only the default scheme (JwtBearer); the route's
/// schemes otherwise run inside <c>UseAuthorization</c>, after the limiter.
/// </summary>
/// <remarks>
/// It does what the authorization middleware does first, with the same <see cref="IPolicyEvaluator"/>: authenticate
/// with the policy's schemes and replace <c>HttpContext.User</c> with the result. Authorization repeats the call,
/// but each scheme's handler keeps its result for the request, so the SDK Key is looked up once. Routes whose
/// policies name no scheme keep the default scheme's user.
/// </remarks>
internal sealed class RouteAuthenticationMiddleware(
    RequestDelegate next,
    IAuthorizationPolicyProvider policies,
    IPolicyEvaluator evaluator
)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.GetEndpoint() is { } endpoint)
        {
            AuthorizationPolicy? policy = await AuthorizationPolicy.CombineAsync(
                policies,
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
                endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>()
            );
            if (policy is { AuthenticationSchemes.Count: > 0 })
            {
                _ = await evaluator.AuthenticateAsync(policy, context);
            }
        }

        await next(context);
    }
}

public static class RouteAuthenticationExtensions
{
    /// <summary>
    /// After <c>UseAuthentication</c>, before the rate limiter: see <see cref="RouteAuthenticationMiddleware"/>.
    /// </summary>
    public static IApplicationBuilder UseRouteAuthentication(this IApplicationBuilder app) =>
        app.UseMiddleware<RouteAuthenticationMiddleware>();
}

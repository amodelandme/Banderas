using Banderas.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;

namespace Banderas.Api.Infrastructure.Auth;

/// <summary>
/// The SDK Key's Project and Environment must be the route's <c>{project}</c> and <c>{environment}</c>
/// (#126): a key opens one Environment only. Otherwise 403, also for a route naming a Project or Environment
/// that doesn't exist, so a key can't probe which ones do.
/// </summary>
internal sealed class SdkKeyScopeRequirement : IAuthorizationRequirement;

/// <summary>
/// Checks <see cref="SdkKeyScopeRequirement"/>, and on success records the key's use
/// (<see cref="SdkKeyUsageGate"/>): a key refused here was presented, not used.
/// </summary>
internal sealed class SdkKeyScopeHandler(SdkKeyUsageGate usage)
    : AuthorizationHandler<SdkKeyScopeRequirement>
{
    /// <summary>The 403's <c>detail</c>. The caller holds the key, so naming the mismatch reveals nothing new.</summary>
    internal const string OtherEnvironmentDetail =
        "This SDK Key is for another Project or Environment.";

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        SdkKeyScopeRequirement requirement
    )
    {
        // Endpoint routing passes the HttpContext as the resource.
        if (
            context.Resource is not HttpContext http
            || !IsKeyFor(context, http)
            || !Guid.TryParse(
                context.User.FindFirst(SdkKeyAuthentication.KeyIdClaim)?.Value,
                out Guid keyId
            )
        )
        {
            context.Fail(new AuthorizationFailureReason(this, OtherEnvironmentDetail));
            return;
        }

        context.Succeed(requirement);
        await usage.RecordAsync(
            keyId,
            http.RequestServices.GetRequiredService<SdkKeyRepository>(),
            http.RequestAborted
        );
    }

    private static bool IsKeyFor(AuthorizationHandlerContext context, HttpContext http) =>
        Matches(context, SdkKeyAuthentication.ProjectClaim, http.GetRouteValue("project"))
        && Matches(
            context,
            SdkKeyAuthentication.EnvironmentClaim,
            http.GetRouteValue("environment")
        );

    private static bool Matches(AuthorizationHandlerContext context, string claim, object? route) =>
        route is string value
        && string.Equals(context.User.FindFirst(claim)?.Value, value, StringComparison.Ordinal);
}

using Banderas.Api.Infrastructure.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Banderas.Api.Infrastructure.Auth;

/// <summary>
/// Gives authorization's 401 and 403 a ProblemDetails body, the same shape as every other error. The
/// default handler still runs first, so the authentication scheme answers the challenge or forbid itself:
/// JwtBearer sets the status and its <c>WWW-Authenticate: Bearer</c> header, with RFC 6750's
/// <c>error="invalid_token"</c> when a token was sent. Covers every policy, the fallback policy included.
/// </summary>
/// <remarks>
/// The 401's <c>detail</c> is generic on purpose: why a token failed (expired, bad signature, wrong audience,
/// revoked SDK Key) is reported only in the header, as RFC 6750 says. A 403's <c>detail</c> is generic too, except
/// for <see cref="SdkKeyScopeHandler"/>'s reason (a key for another Environment), written for the caller.
/// </remarks>
internal sealed class ProblemAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private const string UnauthorizedDetail = "A valid bearer token is required.";
    private const string ForbiddenDetail = "You don't have permission to do this.";

    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult
    )
    {
        await _default.HandleAsync(next, context, policy, authorizeResult);

        // A scheme that wrote its own response (a redirect, a body) keeps it.
        if (context.Response.HasStarted)
        {
            return;
        }

        if (authorizeResult.Challenged)
        {
            await WriteProblemAsync(context, StatusCodes.Status401Unauthorized, UnauthorizedDetail);
        }
        else if (authorizeResult.Forbidden)
        {
            // Only the SDK Key scope check says why: its reason was written for the caller. Another
            // requirement's reason never reaches the body unless it is added here on purpose.
            string detail =
                authorizeResult
                    .AuthorizationFailure?.FailureReasons.Where(r =>
                        r.Handler is SdkKeyScopeHandler
                    )
                    .Select(reason => reason.Message)
                    .FirstOrDefault()
                ?? ForbiddenDetail;
            await WriteProblemAsync(context, StatusCodes.Status403Forbidden, detail);
        }
    }

    private static Task WriteProblemAsync(HttpContext context, int statusCode, string detail) =>
        ProblemResponses.WriteAsync(context, ProblemResponses.Create(context, statusCode, detail));
}

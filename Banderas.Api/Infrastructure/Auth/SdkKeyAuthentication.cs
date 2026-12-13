using System.Security.Claims;
using System.Text.Encodings.Web;
using Banderas.Api.Infrastructure.Persistence;
using Banderas.Domain.ValueObjects;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Banderas.Api.Infrastructure.Auth;

/// <summary>The SdkKey authentication scheme's name and the claims it issues (#126).</summary>
public static class SdkKeyAuthentication
{
    /// <summary>The scheme the evaluate route authenticates with, through <see cref="AuthPolicies.SdkKey"/>.</summary>
    public const string SchemeName = "SdkKey";

    /// <summary>The key's ID: what rate limits partition by, and what the audit log names.</summary>
    public const string KeyIdClaim = "sdk_key_id";

    /// <summary><c>Server</c> or <c>Client</c>.</summary>
    public const string KindClaim = "sdk_key_kind";

    /// <summary>The key of the Project the key belongs to.</summary>
    public const string ProjectClaim = "sdk_key_project";

    /// <summary>The key of the one Environment the key opens.</summary>
    public const string EnvironmentClaim = "sdk_key_environment";

    /// <summary>The bearer token on the request, or <see langword="null"/> when there is none.</summary>
    internal static string? BearerTokenOf(HttpRequest request)
    {
        string? header = request.Headers.Authorization;
        const string Prefix = "Bearer ";
        return header is not null && header.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
            ? header[Prefix.Length..].Trim()
            : null;
    }
}

/// <summary>
/// Authenticates an application by its SDK Key, sent as <c>Authorization: Bearer bnd_…</c> (ADR-0007). The
/// key is looked up by its SHA-256 on every request, with no cache, so a revoked key fails from the next request
/// on. Anything else in the header, a person's JWT included, fails: the route decides the scheme, never the token.
/// The key's last use is recorded later, by <see cref="SdkKeyScopeHandler"/>, once the key is allowed on the route.
/// </summary>
/// <remarks>
/// The lookup is an equality match on the hash's unique index. Its timing can't help an attacker: they choose the
/// key, not its hash, so they can't steer the comparison byte by byte.
/// </remarks>
internal sealed class SdkKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    SdkKeyRepository keys
) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? token = SdkKeyAuthentication.BearerTokenOf(Request);
        if (string.IsNullOrEmpty(token))
        {
            return AuthenticateResult.NoResult();
        }

        // Not even shaped like a key (a JWT, say): no need to ask the database.
        if (!SdkKeySecret.HasKnownPrefix(token))
        {
            return AuthenticateResult.Fail("The bearer token isn't an SDK Key.");
        }

        SdkKeyCredential? credential = await keys.FindActiveByHashAsync(
            SdkKeySecret.Hash(token),
            Context.RequestAborted
        );
        if (credential is null)
        {
            return AuthenticateResult.Fail("Unknown or revoked SDK Key.");
        }

        ClaimsIdentity identity = new(
            [
                new Claim(SdkKeyAuthentication.KeyIdClaim, credential.Id.ToString()),
                new Claim(SdkKeyAuthentication.KindClaim, credential.Kind.ToString()),
                new Claim(SdkKeyAuthentication.ProjectClaim, credential.ProjectKey),
                new Claim(SdkKeyAuthentication.EnvironmentClaim, credential.EnvironmentKey),
            ],
            Scheme.Name
        );
        return AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)
        );
    }

    /// <summary>
    /// 401 with the same <c>WWW-Authenticate</c> header JwtBearer sends (RFC 6750): <c>Bearer</c>, plus
    /// <c>error="invalid_token"</c> when a token was sent and refused. <c>ProblemAuthorizationResultHandler</c>
    /// then writes the body.
    /// </summary>
    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        AuthenticateResult result = await HandleAuthenticateOnceSafeAsync();
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.Append(
            HeaderNames.WWWAuthenticate,
            result.Failure is null ? "Bearer" : "Bearer error=\"invalid_token\""
        );
    }
}

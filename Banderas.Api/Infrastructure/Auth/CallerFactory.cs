using System.Security.Claims;
using Banderas.Api.Shared;

namespace Banderas.Api.Infrastructure.Auth;

/// <summary>Builds the <see cref="Caller"/> from a validated JWT's claims.</summary>
internal static class CallerFactory
{
    /// <summary>The display name claim. Standard OIDC, and the same in Entra ID.</summary>
    public const string NameClaim = "name";

    /// <summary>
    /// The caller, or <c>null</c> when the token has no user ID (or one that is empty once cleaned) or no known role. Role names are matched
    /// exactly, as identity providers issue them; with several, the highest wins.
    /// </summary>
    public static Caller? FromPrincipal(ClaimsPrincipal user, JwtAuthenticationOptions options)
    {
        // A user ID that is empty once cleaned identifies no one, and couldn't be recorded in the audit log.
        string? userId = user.FindFirst(options.UserIdClaim)?.Value;
        if (string.IsNullOrEmpty(userId) || InputSanitizer.Clean(userId)!.Length == 0)
        {
            return null;
        }

        Role[] roles =
        [
            .. user.FindAll(options.RoleClaim)
                .Select(claim => ParseRole(claim.Value))
                .OfType<Role>(),
        ];
        if (roles.Length == 0)
        {
            return null;
        }

        string? name = user.FindFirst(NameClaim)?.Value;
        return new Caller(userId, string.IsNullOrEmpty(name) ? userId : name, roles.Max());
    }

    private static Role? ParseRole(string value) =>
        value switch
        {
            nameof(Role.Viewer) => Role.Viewer,
            nameof(Role.Editor) => Role.Editor,
            nameof(Role.Admin) => Role.Admin,
            _ => null,
        };
}

namespace Banderas.Api.Infrastructure.Auth;

/// <summary>
/// How people's JWTs are validated and read, from the <c>Authentication</c> section (ADR-0008). Any OIDC
/// provider works; Entra ID is the documented default.
/// </summary>
public sealed class JwtAuthenticationOptions
{
    public const string SectionName = "Authentication";

    /// <summary>
    /// The issuer URL. The signing keys come from its OIDC discovery document. Required outside Development,
    /// where <c>dotnet user-jwts</c> configures the issuer and keys under <c>Authentication:Schemes:Bearer</c>.
    /// </summary>
    public string? Authority { get; set; }

    /// <summary>The audience the token must be issued for: the API's app ID URI or client ID.</summary>
    public string? Audience { get; set; }

    /// <summary>The claim that holds <c>Admin</c>, <c>Editor</c> or <c>Viewer</c>. Entra app roles: <c>roles</c>.</summary>
    public string RoleClaim { get; set; } = "roles";

    /// <summary>The claim that identifies the person. Default <c>sub</c>; Entra example: <c>oid</c>.</summary>
    public string UserIdClaim { get; set; } = "sub";
}
